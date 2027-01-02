using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Autoriza la única clasificación de un pedido y acredita después lo que cobró el proveedor.</summary>
public interface IPlatformClassificationOfferService
{
    /// <summary>False si el pedido ya tenía su autorización: nunca se emite otra.</summary>
    Task<Result<bool>> IssueAsync(PlatformClassificationOfferRow row, CancellationToken ct);

    /// <summary>Guarda la referencia que devolvió el proveedor apenas responde, sirva o no la respuesta.</summary>
    Task<Result> RecordGenerationAsync(RequestClassificationPermit permit, string generationId, CancellationToken ct);

    /// <summary>Busca el costo definitivo y lo deja acreditado. Devuelve el intento listo para conciliar o null si sigue pendiente.</summary>
    Task<Result<OpenRouterUsageAttempt?>> CreditAsync(Guid organizationId, Guid operationId, CancellationToken ct);
}
