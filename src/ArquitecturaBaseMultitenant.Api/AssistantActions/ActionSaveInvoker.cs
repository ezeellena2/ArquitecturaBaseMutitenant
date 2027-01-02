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
using ArquitecturaBaseMultitenant.Application.Configuration.Security;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.AssistantActions;

/// <summary>Coordina la autorización y el guardado. El recibo confirmado precede a la versión del borrador.</summary>
internal sealed class ActionSaveInvoker(ICapabilityReadOnlyScope readOnly, IIdempotencyStore store,
    ICurrentUser currentUser, ITenantContext tenant, IDurableIdempotencyService durable, IdempotentRequestContext binding,
    IOptions<IdempotencyOptions> options, TimeProvider clock)
{
    internal sealed record Destination(IReadOnlyList<string> SaveRoutes,
        Func<object, CancellationToken, Task<Result<AssistantActionWriteResult>>> WriteAsync)
    {
        internal Destination(IAssistantActionWriter writer) : this(writer.SaveRoutes, writer.WriteAsync) { }
    }

    private sealed record Input(AssistantActionDraft Draft, uint? Version, ICapabilityCaller Caller,
        CapabilityChannel Channel, Guid TenantId, Guid Owner)
    {
        /// <summary>Lo que mostró la propuesta, con sus identificadores y versiones. Sin esto, la fuente resuelve el borrador.</summary>
        internal AssistantActionResolution? Confirmed { get; init; }
    }

    /// <summary>Guarda un borrador que trae los valores del canal, como los argumentos de una herramienta MCP.</summary>
    internal async Task<Result<object>> InvokeAsync(IAssistantActionSaveSource source, Destination writer,
        AssistantActionDraft draft, uint? version, ICapabilityCaller caller, IdempotentRequest? request, CancellationToken ct)
    {
        var saved = await RunAsync(source, writer, draft, version, null, caller, request, ct);
        if (saved.IsFailure) return Result.Failure<object>(saved.Error);
        return saved.Value.Withheld is { } hidden ? Result.Failure<object>(hidden) : Result.Success(saved.Value.Value);
    }

    /// <summary>
    /// Guarda una propuesta confirmada por sus identificadores: nunca vuelve a buscar por el nombre. Sin clave, solo por MCP y para
    /// las acciones que no dejan comprobante: las protege la versión que la persona vio. Si el acceso se pierde después de guardar, lo
    /// dice <see cref="AssistantActionSaved.Withheld"/>.
    /// </summary>
    internal Task<Result<AssistantActionSaved>> InvokeAsync(IAssistantActionSaveSource source, Destination writer,
        AssistantActionResolution confirmed, ICapabilityCaller caller, IdempotentRequest? request, CancellationToken ct) =>
        RunAsync(source, writer, DraftOf(confirmed), confirmed.BaseVersion, confirmed, caller, request, ct);

    /// <summary>Solo lee el comprobante del intento, con la misma autorización que el guardado.</summary>
    internal async Task<Result<AssistantActionSaved?>> RecoverAsync(AssistantActionResolution confirmed, ICapabilityCaller caller,
        IdempotentRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!IsComplete(request)) return RequestErrors.InvalidRequest;
        if (InputOf(DraftOf(confirmed), confirmed.BaseVersion, confirmed, caller) is not { } input) return CapabilityErrors.NotAvailable;
        if (await AuthorizeAsync(input, input.Draft.CompanyId, ct) is { } denied) return denied;
        using var authorization = binding.EnterAction(caller, input.TenantId, input.Owner);
        var recovered = await RecoverAsync(input, request, ct);
        if (recovered is null) return Result.Success<AssistantActionSaved?>(null);
        return recovered.IsFailure ? recovered.Error : recovered.Value;
    }

    private static AssistantActionDraft DraftOf(AssistantActionResolution confirmed) => new(confirmed.Action, null, [])
    {
        TargetId = confirmed.TargetId,
        CompanyId = confirmed.CompanyId,
    };

    private static bool IsComplete(IdempotentRequest request) => request.Key != Guid.Empty
        && !string.IsNullOrWhiteSpace(request.Route) && !string.IsNullOrWhiteSpace(request.BodyHash);

    private Input? InputOf(AssistantActionDraft draft, uint? version, AssistantActionResolution? confirmed, ICapabilityCaller caller) =>
        tenant.TenantId is { } tenantId && tenantId != Guid.Empty && Owner(caller.Channel) is { } owner && owner != Guid.Empty
            ? new Input(draft, version, caller, caller.Channel, tenantId, owner) { Confirmed = confirmed } : null;

    private async Task<Result<AssistantActionSaved>> RunAsync(IAssistantActionSaveSource source, Destination writer, AssistantActionDraft draft,
        uint? version, AssistantActionResolution? confirmed, ICapabilityCaller caller, IdempotentRequest? request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var action = draft.Action;
        if (InputOf(draft, version, confirmed, caller) is not { } input || !writer.SaveRoutes.Contains(action.SaveRoute, StringComparer.Ordinal)
            || !source.Definitions.Contains(action))
            return CapabilityErrors.NotAvailable;
        if (request is not null && !IsComplete(request)) return RequestErrors.InvalidRequest;
        if (caller.Channel != CapabilityChannel.Mcp
            && (action.ConfirmIn != AssistantActionConfirmIn.Chat || request is null
                || (confirmed is null && action.Kind is AssistantActionKind.Edit or AssistantActionKind.Remove && version is null)))
            return CapabilityErrors.NotAvailable;

        var initial = await AuthorizeAsync(input, draft.CompanyId, ct);
        if (initial is not null) return initial;

        if (request is null) return await ExecuteAsync(source, writer, input, null, ct);
        using var authorization = binding.EnterAction(caller, input.TenantId, input.Owner);
        var recovered = await RecoverAsync(input, request, ct);
        if (recovered is not null) return recovered;

        var reservation = await store.ReserveAsync(input.TenantId, input.Owner, request.Key, request.BodyHash, request.Route, ct);
        return reservation.State switch
        {
            IdempotencyReservationState.Reserved => await ExecuteAsync(source, writer, input, (reservation.Id, request), ct),
            IdempotencyReservationState.Reused => RequestErrors.IdempotencyKeyReused,
            IdempotencyReservationState.InProgress => await RecoverAsync(input, request, ct)
                ?? await TakeOverAsync(source, writer, input, (reservation.Id, request), ct),
            IdempotencyReservationState.Replay when reservation.Reference is { } reference => await ReplayAsync(input, reference, ct),
            _ => throw new InvalidOperationException("Unknown or incomplete action reservation."),
        };
    }

    // Una reserva sin comprobante y más vieja que el tope quedó de una copia que se cortó antes del commit, como en el filtro HTTP.
    private async Task<Result<AssistantActionSaved>> TakeOverAsync(IAssistantActionSource source, Destination writer, Input input,
        (Guid Id, IdempotentRequest Request) reserved, CancellationToken ct)
    {
        var createdBefore = clock.GetUtcNow().UtcDateTime.AddMinutes(-options.Value.StaleReservationMinutes);
        return await store.TakeOverStaleAsync(reserved.Id, createdBefore, ct) is { } taken
            ? await ExecuteAsync(source, writer, input, (taken, reserved.Request), ct) : RequestErrors.InProgress;
    }

    private Guid? Owner(CapabilityChannel channel) => channel switch
    {
        CapabilityChannel.Mcp => currentUser.IntegrationCredentialId,
        CapabilityChannel.WhatsApp when currentUser.IntegrationCredentialId is null => currentUser.UserId,
        _ => null,
    };

    private async Task<Result<AssistantActionSaved>> ExecuteAsync(IAssistantActionSource source, Destination writer, Input input,
        (Guid Id, IdempotentRequest Request)? reserved, CancellationToken ct)
    {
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
            if (reserved is { } unfinished) await store.ReleaseAsync(unfinished.Id, CancellationToken.None);
            throw;
        }

        if (denied is not null) return await RejectAsync(input, reserved, denied, ct);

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
                return await RejectAsync(input, reserved, RequestErrors.ConcurrencyConflict, ct);
            }
            catch (Exception exception) when (reserved is not null && binding.CommittedBinding is null
                && (DatabaseFailure.IsRolledBack(exception) || readOnly.IsStatementTimeout(exception)))
            {
                // Una falla que no asegura la reversión deja la clave tomada: pudo haber guardado, y repetirla duplicaría.
                if (await CloseUnsavedAsync(input, reserved.Value, ct) is { } saved) return saved;
                throw;
            }
            if (result.IsFailure)
                return binding.CommittedBinding is null ? await RejectAsync(input, reserved, result.Error, ct)
                    : AssistantActionSaved.WithoutAccess(result.Error, alreadySaved: false);
            if (reserved is { } completed)
            {
                var reference = result.Value.Reference;
                if (reference is null || binding.CommittedBinding != (reference.Kind, reference.Id))
                    throw new InvalidOperationException("An idempotent action requires a confirmed binding.");
                await store.CompleteReferenceAsync(completed.Id, reference, CancellationToken.None);
            }
        }
        finally
        {
            if (scope is null && reserved is not null) binding.Request = null;
        }
        if (await AuthorizeAsync(input, prepared.Value.CompanyId, ct) is { } revoked)
            return AssistantActionSaved.WithoutAccess(revoked, alreadySaved: false);
        return new AssistantActionSaved(result.Value.Value, AlreadySaved: false) { Path = result.Value.Path };
    }

    private async Task<Result<AssistantActionSaved>?> RecoverAsync(Input input, IdempotentRequest request, CancellationToken ct)
    {
        var recovered = await durable.ValidateAsync(request, ct);
        ct.ThrowIfCancellationRequested();
        if (recovered.IsFailure) return Result.Failure<AssistantActionSaved>(recovered.Error);
        return recovered.Value is { } reference ? await ReplayAsync(input, reference, ct) : null;
    }

    private async Task<Result<AssistantActionSaved>> ReplayAsync(Input input, IdempotentReference reference, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var replay = await durable.ReplayAsync(reference.Kind, reference.Id, ct);
        if (replay.IsFailure) return AssistantActionSaved.WithoutAccess(replay.Error, alreadySaved: true);
        if (await AuthorizeAsync(input, input.Draft.CompanyId, ct) is { } denied) return AssistantActionSaved.WithoutAccess(denied, alreadySaved: true);
        return new AssistantActionSaved(AssistantActionWriteResult.FromReceipt(replay.Value).Value, AlreadySaved: true);
    }

    private async Task<Result<AssistantActionSaved>> RejectAsync(Input input, (Guid Id, IdempotentRequest Request)? reserved, Error error,
        CancellationToken ct) =>
        reserved is { } unsaved && await CloseUnsavedAsync(input, unsaved, ct) is { } saved ? saved : error;

    // Este intento no guardó nada. Si se demoró más que el tope, otra copia pudo retomar la reserva y confirmar lo mismo: entonces el
    // rechazo es por lo ya hecho, y vale ese comprobante. Si no hay ninguno, la clave queda libre para el reintento.
    private async Task<Result<AssistantActionSaved>?> CloseUnsavedAsync(Input input, (Guid Id, IdempotentRequest Request) reserved,
        CancellationToken ct)
    {
        IdempotentReference? confirmed = null;
        try
        {
            if (ct.IsCancellationRequested) return null;
            var found = await durable.ValidateAsync(reserved.Request, ct);
            if (found.IsFailure) return Result.Failure<AssistantActionSaved>(found.Error);
            confirmed = found.Value;
        }
        finally
        {
            if (confirmed is null) await store.ReleaseAsync(reserved.Id, CancellationToken.None);
            else await store.CompleteReferenceAsync(reserved.Id, confirmed, CancellationToken.None);
        }
        return confirmed is null ? null : await ReplayAsync(input, confirmed, ct);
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
                    if (input.Confirmed is { } confirmed) return await PrepareConfirmedAsync(isolated, confirmed, input.Channel, inner);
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

    // La fuente relee por id lo que nombró la propuesta. Lo que cambió desde que se mostró, aunque sea un rol, no se guarda.
    private static async Task<Result<AssistantActionSaveRequest>> PrepareConfirmedAsync(IAssistantActionSaveSource source,
        AssistantActionResolution confirmed, CapabilityChannel channel, CancellationToken ct)
    {
        // Abrir la pantalla es la regla del chat. Por MCP se confirma en la vista, que muestra todo lo que se guarda.
        var screenOnly = channel != CapabilityChannel.Mcp;
        if ((screenOnly && confirmed.NeedsScreen) || confirmed.Values.Any(value => value.Doubt is not null)) return CapabilityErrors.NotAvailable;
        var review = await source.ReviewAsync(confirmed, ct);
        if (review.IsFailure) return review.Error;
        if (screenOnly && review.Value.NeedsScreen) return CapabilityErrors.NotAvailable;
        var target = review.Value.Target;
        var sameVersion = confirmed.BaseVersion == target?.Version || (confirmed.BaseVersion is null && target?.Version == 0);
        if (target?.Id != confirmed.TargetId || !sameVersion
            || !confirmed.References.ToHashSet().SetEquals(review.Value.References)) return RequestErrors.ConcurrencyConflict;
        return await source.ValidateAsync(confirmed, confirmed.BaseVersion, ct);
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

    /// <summary>El permiso, el módulo y la empresa de una acción para quien llama, ahora. <c>null</c> si puede.</summary>
    internal static async Task<Error?> PermissionAsync(ICapabilityCaller caller, AssistantActionDefinition action, Guid? companyId,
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
