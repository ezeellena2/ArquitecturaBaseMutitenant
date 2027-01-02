using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Proyección financiera local. Consultar nunca abre una conexión ni inicia una solicitud.</summary>
public interface IPlatformClassificationOfferReader
{
    Task<PlatformClassificationOfferRow?> FindAsync(Guid organizationId, Guid operationId, CancellationToken ct);
    Task<PlatformClassificationReceiptRow?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct);
}
