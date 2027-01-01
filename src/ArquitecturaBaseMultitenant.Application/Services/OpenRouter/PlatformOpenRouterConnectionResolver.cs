using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>
/// Abre la conexión de Plataforma para el intento autorizado y devuelve solo la referencia comprobada.
/// No toma la reserva, no habilita el envío y no sustituye la cuenta si falla la apertura.
/// </summary>
internal sealed class PlatformOpenRouterConnectionResolver(IOpenRouterConnectionRepository repository,
    IOpenRouterReservedUsageSource source, IPayloadProtector protector, OpenRouterConnectionResolver resolver)
{
    internal async Task<Result<OpenRouterUsageConnection>> OpenAsync(OpenRouterUsageAttempt attempt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var binding = attempt.Binding;
        if (binding.Account.Owner != OpenRouterOwner.Platform || binding.ConnectionId != PlatformOpenRouterConnection.SingletonId)
            return AccessErrors.Wrong;

        var authorized = await CheckAsync(attempt, null, ct);
        if (authorized.IsFailure) return authorized.Error;

        var (version, row) = await repository.ReadAsync(ct);
        ct.ThrowIfCancellationRequested();
        if (row is null || version != authorized.Value.Version) return AccessErrors.Wrong;
        var opened = new OpenRouterUsageConnection(PlatformOpenRouterConnection.SingletonId, null, version, authorized.Value.CanInfer);
        // La autorización inicial no cubre una revocación mientras se esperaba la fila.
        var valid = await CheckAsync(attempt, opened, ct);
        if (valid.IsFailure) return valid.Error;

        var usable = CanOpen(row);
        ct.ThrowIfCancellationRequested();
        if (!usable) return AccessErrors.Wrong;

        return await CheckAsync(attempt, opened, ct);
    }

    private async Task<Result<OpenRouterUsageConnection>> CheckAsync(OpenRouterUsageAttempt attempt,
        OpenRouterUsageConnection? opened, CancellationToken ct)
    {
        var (current, reservation) = await source.ReadAsync(attempt, OpenRouterUsagePhase.Dispatch, ct);
        return resolver.Resolve(attempt, current, reservation, opened ?? current?.Connection, ct);
    }

    // La proyección de uso puede seguir mostrando la versión anterior a una rotación.
    internal async Task<bool> IsCurrentAsync(OpenRouterUsageConnection opened, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (opened.Id != PlatformOpenRouterConnection.SingletonId || opened.OrganizationId.HasValue || !opened.CanInfer)
            return false;
        var (version, row) = await repository.ReadAsync(ct);
        ct.ThrowIfCancellationRequested();
        return row is not null && version == opened.Version;
    }

    private bool CanOpen(PlatformOpenRouterConnection row) =>
        protector.TryUnprotect(row.ProtectedKey, PlatformOpenRouterConnection.ProtectionScope) is { } key
        && PlatformOpenRouterConnection.IsUsableKey(key);
}
