using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.Mcp;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp.Writers;

/// <summary>Autoriza, resuelve y valida antes de delegar la escritura al mismo servicio de la ruta HTTP.</summary>
internal sealed class McpActionInvoker(IEnumerable<IMcpActionWriter> writers, ICapabilityReadOnlyScope readOnly,
    IIdempotencyStore store, ICurrentUser currentUser, ITenantContext tenant)
{
    internal async Task<Result<object>> InvokeAsync(IAssistantActionSource source, AssistantActionDefinition action, string toolName,
        JsonElement arguments, ICapabilityCaller caller, CancellationToken ct)
    {
        var writer = writers.SingleOrDefault(candidate => candidate.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal));
        if (writer is null || source is not IAssistantActionSaveSource || currentUser.IntegrationCredentialId is not { } credentialId
            || tenant.TenantId is not { } tenantId)
            return CapabilityErrors.NotAvailable;

        var input = McpActionArguments.Parse(action, arguments);
        if (input.IsFailure) return input.Error;
        var initial = await AuthorizeAsync(caller, action, input.Value.Draft.CompanyId, ct);
        if (initial is not null) return initial;

        if (input.Value.Key is not { } key)
            return await ExecuteAsync(source, writer, input.Value, caller, null, ct);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(arguments.GetRawText())));
        var reservation = await store.ReserveAsync(tenantId, credentialId, key, hash, $"mcp:{toolName}", ct);
        return reservation.State switch
        {
            IdempotencyReservationState.Reserved => await ExecuteAsync(source, writer, input.Value, caller, reservation.Id, ct),
            IdempotencyReservationState.Reused => RequestErrors.IdempotencyKeyReused,
            IdempotencyReservationState.InProgress => RequestErrors.InProgress,
            IdempotencyReservationState.Replay when reservation.Reference is { } reference => McpActionWriteResult.FromReference(reference).Value,
            _ => throw new InvalidOperationException("Unknown or incomplete MCP idempotency reservation."),
        };
    }

    private async Task<Result<object>> ExecuteAsync(IAssistantActionSource source, IMcpActionWriter writer, McpActionArguments input,
        ICapabilityCaller caller, Guid? reservation, CancellationToken ct)
    {
        Result<AssistantActionSaveRequest> prepared;
        Error? denied;
        try
        {
            prepared = await PrepareAsync(source, input, ct);
            denied = prepared.IsFailure ? prepared.Error
                : await AuthorizeAsync(caller, input.Draft.Action, prepared.Value.CompanyId, ct);
        }
        catch
        {
            // La fuente corre en solo lectura. Si se interrumpe esta fase, ningún efecto pudo guardarse.
            if (reservation is { } unfinished) await store.ReleaseAsync(unfinished, CancellationToken.None);
            throw;
        }

        if (denied is not null) return await RejectAsync(reservation, denied);

        Result<McpActionWriteResult> result;
        try
        {
            result = await writer.WriteAsync(prepared.Value.Request, ct);
        }
        catch (ConcurrencyConflictException)
        {
            return await RejectAsync(reservation, RequestErrors.ConcurrencyConflict);
        }
        // Una excepción incierta del servicio o del Complete conserva la reserva: el efecto pudo haberse guardado.
        if (result.IsFailure) return await RejectAsync(reservation, result.Error);
        if (reservation is { } completed)
        {
            var reference = result.Value.Reference
                ?? throw new InvalidOperationException("An idempotent MCP write must return a reference.");
            await store.CompleteReferenceAsync(completed, reference, CancellationToken.None);
        }
        if (await AuthorizeAsync(caller, input.Draft.Action, prepared.Value.CompanyId, ct) is { } revoked) return revoked;
        return result.Value.Value;
    }

    private async Task<Result<object>> RejectAsync(Guid? reservation, Error error)
    {
        if (reservation is { } id) await store.ReleaseAsync(id, CancellationToken.None);
        return error;
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareAsync(IAssistantActionSource source, McpActionArguments input,
        CancellationToken ct)
    {
        try
        {
            return await readOnly.RunAsync<IEnumerable<IAssistantActionSource>, Result<AssistantActionSaveRequest>>(
                async (sources, inner) =>
                {
                    var isolated = sources.OfType<IAssistantActionSaveSource>().Single(candidate =>
                        candidate.GetType() == source.GetType() && candidate.Definitions.Any(action => action.Key == input.Draft.Action.Key));
                    var resolved = await isolated.ResolveAsync(input.Draft, inner);
                    if (resolved.IsFailure) return resolved.Error;
                    if (input.Version is { } version && resolved.Value.BaseVersion != version)
                        return RequestErrors.ConcurrencyConflict;
                    var uncertain = resolved.Value.Values.Where(value => value.Doubt is not null).ToArray();
                    if (uncertain.Length > 0)
                        return new ValidationError(uncertain.ToDictionary(value => value.Field, value => new[] { value.Doubt! }, StringComparer.Ordinal));
                    return await isolated.ValidateAsync(resolved.Value, input.Version, inner);
                }, ct);
        }
        catch (Exception exception) when (!ct.IsCancellationRequested && readOnly.IsStatementTimeout(exception))
        {
            return ReportQueryErrors.Timeout;
        }
    }

    private static async Task<Error?> AuthorizeAsync(ICapabilityCaller caller, AssistantActionDefinition action, Guid? companyId,
        CancellationToken ct)
    {
        var requirement = action.Requirement;
        if (requirement.Permission is not { } permission) return CapabilityErrors.NotAvailable;
        if (requirement.Kind == AssistantActionRequirementKind.Organization)
        {
            if (!await caller.CanInvokeAsync(Access.Business, [permission], action.Module, null, ct)) return CapabilityErrors.NotAvailable;
            if (companyId is null || await caller.CanInvokeAsync(Access.Business, [permission], action.Module, companyId, ct)) return null;
        }
        else if (requirement.Kind == AssistantActionRequirementKind.Company)
        {
            if (companyId is null) return CompanyErrors.NotFound;
            if (await caller.CanInvokeAsync(Access.Business, [permission], action.Module, companyId, ct)
                || (requirement.OrganizationPermission is { } organization
                    && await caller.CanInvokeAsync(Access.Business, [organization], action.Module, companyId, ct))) return null;
        }
        else return CapabilityErrors.NotAvailable;
        return CompanyErrors.NotFound;
    }
}
