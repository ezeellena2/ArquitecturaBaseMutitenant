using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Evidencia local emitida para la revisión autorizada de un pedido. La lectura vigente acredita
/// el vínculo de Plataforma y los dos límites. El permiso contable no concede permiso de uso.
/// </summary>
public interface IPlatformClassificationSource
{
    Task<PlatformClassificationOrigin?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct);
    Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct);
}
