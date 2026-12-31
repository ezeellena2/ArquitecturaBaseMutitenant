using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>
/// Antes de la toma exclusiva, coteja la referencia abierta con la lectura vigente y el vínculo original.
/// Devuelve la misma instancia sin secretos. No busca otra conexión, toma la reserva ni envía.
/// </summary>
internal sealed class OpenRouterConnectionResolver(TimeProvider timeProvider)
{
    internal Result<OpenRouterUsageConnection> Resolve(OpenRouterUsageAttempt attempt, OpenRouterUsageScope? current,
        OpenRouterUsageReservation? reservation, OpenRouterUsageConnection? opened, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (opened is null || current?.Connection != opened) return AccessErrors.Wrong;

        var allowed = OpenRouterReservedUsagePolicy.Revalidate(attempt, OpenRouterUsagePhase.Dispatch,
            current, reservation, timeProvider.GetUtcNow().UtcDateTime);
        ct.ThrowIfCancellationRequested();
        return allowed.IsSuccess ? opened : allowed.Error;
    }
}
