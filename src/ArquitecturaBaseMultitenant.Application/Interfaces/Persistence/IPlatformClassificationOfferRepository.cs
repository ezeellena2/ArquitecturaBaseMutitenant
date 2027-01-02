using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Escritura de la autorización única por pedido y de la evidencia de su cargo. Sin contenido ni claves.</summary>
public interface IPlatformClassificationOfferRepository
{
    /// <summary>El pedido admite una sola autorización, también entre copias. Devuelve false si ya la tenía.</summary>
    Task<bool> TryAddAsync(PlatformClassificationOfferRow row, CancellationToken ct);

    Task<string?> FindGenerationAsync(Guid operationId, Guid attemptId, CancellationToken ct);

    /// <summary>La primera referencia queda fija. Otra distinta para el mismo intento se rechaza.</summary>
    Task<bool> SetGenerationAsync(Guid operationId, Guid attemptId, string generationId, CancellationToken ct);

    Task ConfirmAsync(OpenRouterReceiptReading receipt, CancellationToken ct);
}
