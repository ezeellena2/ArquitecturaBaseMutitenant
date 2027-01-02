using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Una operación por llamada. Solo una toma confirmada permite iniciar el intento.</summary>
internal interface IOpenRouterUsageService
{
    Task<Result> ReserveAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);
    Task<Result> ClaimAsync(OpenRouterUsageAttempt attempt, OpenRouterUsageConnection opened, CancellationToken ct);
    Task<Result> ReconcileAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);

    /// <summary>Devuelve el máximo de un intento tomado que el proveedor rechazó sin generar. No habilita otro envío.</summary>
    Task<Result> ReleaseRejectedAsync(OpenRouterUsageAttempt attempt, CancellationToken ct);
}
