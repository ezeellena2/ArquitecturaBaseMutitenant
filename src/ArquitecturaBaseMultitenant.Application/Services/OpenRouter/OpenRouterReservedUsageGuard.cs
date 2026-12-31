using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Services.OpenRouter;

/// <summary>Revalida cada intento y entrega con datos actuales. El despacho requiere además una toma exclusiva.</summary>
internal sealed class OpenRouterReservedUsageGuard(IOpenRouterReservedUsageSource source, TimeProvider clock)
{
    internal async Task<Result> RevalidateAsync(OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var (current, reservation) = await source.ReadAsync(attempt, phase, ct);
        ct.ThrowIfCancellationRequested();
        return OpenRouterReservedUsagePolicy.Revalidate(attempt, phase, current, reservation, clock.GetUtcNow().UtcDateTime);
    }
}
