using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>
/// Participa de la transacción de Plataforma. El bloqueo de configuración se conserva hasta el commit y precede
/// a la comprobación de fecha. Los plazos se modifican exclusivamente desde Configuración.
/// </summary>
public interface IModulePriceRepository
{
    Task<ModuleTermsRow> LockTermsAsync(CancellationToken ct);
    Task<bool> ExistsAsync(string key, DateOnly startsOn, CancellationToken ct);
    void Add(ModulePublishedPriceRow publication, string reason);
}
