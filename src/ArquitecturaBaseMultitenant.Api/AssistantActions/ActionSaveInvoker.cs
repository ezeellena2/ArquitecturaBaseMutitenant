using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.AssistantActions;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Coordina la autorización y el guardado. El recibo confirmado precede a la versión del borrador.</summary>
internal sealed class ActionSaveInvoker(ICapabilityReadOnlyScope readOnly, IIdempotencyStore store,
    ICurrentUser currentUser, ITenantContext tenant, IDurableIdempotencyService durable, IdempotentRequestContext binding)
{
    internal sealed record Destination(IReadOnlyList<string> SaveRoutes,
        Func<object, CancellationToken, Task<Result<AssistantActionWriteResult>>> WriteAsync)
    {
        internal Destination(IAssistantActionWriter writer) : this(writer.SaveRoutes, writer.WriteAsync) { }
    }

    private sealed record Input(AssistantActionDraft Draft, uint? Version, ICapabilityCaller Caller,
        CapabilityChannel Channel, Guid TenantId, Guid Owner);

    internal async Task<Result<object>> InvokeAsync(IAssistantActionSaveSource source, Destination writer,
        AssistantActionDraft draft, uint? version, ICapabilityCaller caller, IdempotentRequest? request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var action = draft.Action;
        if (tenant.TenantId is not { } tenantId || tenantId == Guid.Empty || Owner(caller.Channel) is not { } owner
            || owner == Guid.Empty || !writer.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal)
            || !source.Definitions.Contains(action))
            return CapabilityErrors.NotAvailable;
        if (request is not null && (request.Key == Guid.Empty || string.IsNullOrWhiteSpace(request.Route)
            || string.IsNullOrWhiteSpace(request.BodyHash))) return RequestErrors.InvalidRequest;
        if (caller.Channel != CapabilityChannel.Mcp
            && (action.ConfirmIn != AssistantActionConfirmIn.Chat || request is null
                || (action.Kind is AssistantActionKind.Edit or AssistantActionKind.Remove && version is null)))
            return CapabilityErrors.NotAvailable;

        var input = new Input(draft, version, caller, caller.Channel, tenantId, owner);
        var initial = await AuthorizeAsync(input, draft.CompanyId, ct);
        if (initial is not null) return initial;

        if (request is null) return await ExecuteAsync(source, writer, input, null, ct);
        using var authorization = binding.EnterAction(caller, tenantId, owner);
        var recovered = await RecoverAsync(input, request, ct);
        if (recovered is not null) return recovered;

        var reservation = await store.ReserveAsync(tenantId, owner, request.Key, request.BodyHash, request.Route, ct);
        return reservation.State switch
        {
            IdempotencyReservationState.Reserved => await ExecuteAsync(source, writer, input, (reservation.Id, request), ct),
            IdempotencyReservationState.Reused => RequestErrors.IdempotencyKeyReused,
            IdempotencyReservationState.InProgress => await RecoverAsync(input, request, ct) ?? RequestErrors.InProgress,
            IdempotencyReservationState.Replay when reservation.Reference is { } reference => await ReplayAsync(input, reference, ct),
            _ => throw new InvalidOperationException("Unknown or incomplete action reservation."),
        };
    }

    private Guid? Owner(CapabilityChannel channel) => channel switch
    {
        CapabilityChannel.Mcp => currentUser.IntegrationCredentialId,
        CapabilityChannel.WhatsApp when currentUser.IntegrationCredentialId is null => currentUser.UserId,
        _ => null,
    };

    private async Task<Result<object>> ExecuteAsync(IAssistantActionSource source, Destination writer, Input input,
        (Guid Id, IdempotentRequest Request)? reserved, CancellationToken ct)
    {
        var reservation = reserved?.Id;
        Result<AssistantActionSaveRequest> prepared;
        Error? denied;
        try
        {
            ct.ThrowIfCancellationRequested();
            prepared = await PrepareAsync(source, input, ct);
            denied = prepared.IsFailure ? prepared.Error
                : await AuthorizeAsync(input, prepared.Value.CompanyId, ct);
        }
        catch
        {
            // La fuente corre en solo lectura. Si se interrumpe esta fase, ningún efecto pudo guardarse.
            if (reservation is { } unfinished) await store.ReleaseAsync(unfinished, CancellationToken.None);
            throw;
        }

        if (denied is not null) return await RejectAsync(reservation, denied);

        Result<AssistantActionWriteResult> result;
        using var scope = input.Channel != CapabilityChannel.Mcp && reserved is { } person
            ? binding.Enter(person.Request) : null;
        if (scope is null && reserved is { } active) binding.Request = active.Request;
        try
        {
            try
            {
                using var mcp = reserved is null
                    ? binding.EnterUnreservedMcpWrite(input.Caller, input.TenantId, input.Owner) : null;
                result = await writer.WriteAsync(prepared.Value.Request, ct);
            }
            catch (ConcurrencyConflictException) when (binding.CommittedBinding is null)
            {
                return await RejectAsync(reservation, RequestErrors.ConcurrencyConflict);
            }
            catch (Exception exception) when (reservation is { } cut && binding.CommittedBinding is null
                && readOnly.IsStatementTimeout(exception))
            {
                // El tope de la consulta deshizo la transacción: nada quedó guardado y la clave se libera para el reintento.
                await store.ReleaseAsync(cut, CancellationToken.None);
                throw;
            }
            if (result.IsFailure)
                return binding.CommittedBinding is null ? await RejectAsync(reservation, result.Error) : result.Error;
            if (reservation is { } completed)
            {
                var reference = result.Value.Reference;
                if (reference is null || binding.CommittedBinding != (reference.Kind, reference.Id))
                    throw new InvalidOperationException("An idempotent action requires a confirmed binding.");
                await store.CompleteReferenceAsync(completed, reference, CancellationToken.None);
            }
        }
        finally
        {
            if (scope is null && reserved is not null) binding.Request = null;
        }
        if (await AuthorizeAsync(input, prepared.Value.CompanyId, ct) is { } revoked) return revoked;
        return result.Value.Value;
    }

    private async Task<Result<object>?> RecoverAsync(Input input, IdempotentRequest request, CancellationToken ct)
    {
        var recovered = await durable.ValidateAsync(request, ct);
        ct.ThrowIfCancellationRequested();
        if (recovered.IsFailure) return Result.Failure<object>(recovered.Error);
        return recovered.Value is { } reference ? await ReplayAsync(input, reference, ct) : null;
    }

    private async Task<Result<object>> ReplayAsync(Input input, IdempotentReference reference, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var replay = await durable.ReplayAsync(reference.Kind, reference.Id, ct);
        if (replay.IsFailure) return replay.Error;
        if (await AuthorizeAsync(input, input.Draft.CompanyId, ct) is { } denied) return denied;
        return AssistantActionWriteResult.FromReceipt(replay.Value).Value;
    }

    private async Task<Result<object>> RejectAsync(Guid? reservation, Error error)
    {
        if (reservation is { } id) await store.ReleaseAsync(id, CancellationToken.None);
        return error;
    }

    private async Task<Result<AssistantActionSaveRequest>> PrepareAsync(IAssistantActionSource source, Input input,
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
                    if (input.Channel != CapabilityChannel.Mcp && resolved.Value.NeedsScreen)
                        return CapabilityErrors.NotAvailable;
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

    /// <summary>
    /// Los otros módulos que pide la ruta que guarda, como la compuerta de su <c>[FeatureGate]</c>: <see
    /// cref="ICapabilityCaller.CanInvokeAsync"/> mira uno solo, el de <see cref="AssistantActionDefinition.Module"/>.
    /// </summary>
    internal static async Task<bool> AlsoRequiredModulesOnAsync(ICapabilityCaller caller, AssistantActionDefinition action,
        CancellationToken ct)
    {
        foreach (var module in action.AlsoRequires)
            if (!await caller.CanInvokeAsync(Access.Business, [], module, null, ct)) return false;
        return true;
    }

    private bool SameOwner(Input input) =>
        input.Caller.Channel == input.Channel && input.Caller.Access == Access.Business && currentUser.Access == Access.Business
        && tenant.TenantId == input.TenantId && Owner(input.Channel) == input.Owner;

    private async Task<Error?> AuthorizeAsync(Input input, Guid? companyId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!SameOwner(input)) return CapabilityErrors.NotAvailable;
        var denied = await PermissionAsync(input.Caller, input.Draft.Action, companyId, ct);
        ct.ThrowIfCancellationRequested();
        return SameOwner(input) ? denied : CapabilityErrors.NotAvailable;
    }

    private static async Task<Error?> PermissionAsync(ICapabilityCaller caller, AssistantActionDefinition action, Guid? companyId,
        CancellationToken ct)
    {
        if (!action.Exposure.Allows(caller.Channel, Access.Business)) return CapabilityErrors.NotAvailable;
        var requirement = action.Requirement;
        if (requirement.Permission is not { } permission || !await AlsoRequiredModulesOnAsync(caller, action, ct))
            return CapabilityErrors.NotAvailable;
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
