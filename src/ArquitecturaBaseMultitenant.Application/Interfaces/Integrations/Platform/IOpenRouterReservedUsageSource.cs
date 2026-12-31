using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;

/// <summary>
/// Relee en el servidor el ámbito vigente y la reserva de la operación para este intento y fase.
/// Si no puede acreditar un dato devuelve null en esa parte. La lectura no toma ni renueva la reserva.
/// </summary>
internal interface IOpenRouterReservedUsageSource
{
    Task<(OpenRouterUsageScope? Current, OpenRouterUsageReservation? Reservation)> ReadAsync(
        OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase, CancellationToken ct);
}
