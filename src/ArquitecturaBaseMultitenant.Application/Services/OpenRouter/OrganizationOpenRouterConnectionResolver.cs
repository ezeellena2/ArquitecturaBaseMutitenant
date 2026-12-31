using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Abre únicamente la conexión propia de la organización activa y devuelve su referencia sin la clave.</summary>
internal sealed class OrganizationOpenRouterConnectionResolver(ITenantContext tenant,
    IOrganizationOpenRouterConnectionRepository repository, IOpenRouterReservedUsageSource source,
    IPayloadProtector protector, OpenRouterConnectionResolver resolver)
{
    internal async Task<Result<OpenRouterUsageConnection>> OpenAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var binding = attempt.Binding;
        if (binding.Account.Owner != OpenRouterOwner.Organization || binding.Account.OrganizationId is not { } id
            || id == Guid.Empty || id != binding.Actor.OrganizationId || id != binding.ConnectionId || !Active(id))
            return AccessErrors.Wrong;

        var initial = await CheckAsync(attempt, null, ct);
        if (initial.IsFailure) return initial.Error;

        var row = await repository.ReadAsync(ct);
        ct.ThrowIfCancellationRequested();
        if (!Active(id) || row.OrganizationId != id || row.Version != binding.ConnectionVersion || row.ProtectedKey is null)
            return AccessErrors.Wrong;

        // Una sola fila por organización. La autorización de inferencia viene del ámbito, no de la prueba de cuenta.
        var opened = new OpenRouterUsageConnection(row.OrganizationId, row.OrganizationId, row.Version, initial.Value.CanInfer);
        var before = await CheckAsync(attempt, opened, ct);
        if (before.IsFailure) return before.Error;

        var usable = CanOpen(row);
        ct.ThrowIfCancellationRequested();
        if (!usable || !Active(id)) return AccessErrors.Wrong;

        // La reserva o la autorización pudieron cambiar mientras se abría la clave.
        return await CheckAsync(attempt, opened, ct);
    }

    private bool CanOpen(OrganizationOpenRouterConnection row) =>
        OrganizationOpenRouterKeyResolver.OpenCurrent(protector, row) is { } key
        && PlatformOpenRouterConnection.IsUsableKey(key);

    private bool Active(Guid id) => tenant.TenantKind == TenantKind.Business && tenant.TenantId == id;

    private async Task<Result<OpenRouterUsageConnection>> CheckAsync(OpenRouterUsageAttempt attempt,
        OpenRouterUsageConnection? opened, CancellationToken ct)
    {
        var (current, reservation) = await source.ReadAsync(attempt, OpenRouterUsagePhase.Dispatch, ct);
        ct.ThrowIfCancellationRequested();
        if (!Active(attempt.Binding.ConnectionId)) return AccessErrors.Wrong;
        return resolver.Resolve(attempt, current, reservation, opened ?? current?.Connection, ct);
    }
}
