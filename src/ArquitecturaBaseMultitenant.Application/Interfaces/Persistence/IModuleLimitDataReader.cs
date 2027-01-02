using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Solo las revisiones indicadas por la cobertura y las excepciones de la organización autorizada.</summary>
public interface IModuleLimitDataReader
{
    Task<IReadOnlyList<ModulePriceRow>> ListPricesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    /// <summary>La versión, el motivo y el último día de cada excepción guardada. Solo para Plataforma.</summary>
    Task<IReadOnlyList<ModuleOverrideDetailRow>> ListOverrideDetailsAsync(Guid organizationId, CancellationToken ct);
    Task<IReadOnlyList<ModuleOverrideRow>> ListOverridesAsync(Guid organizationId, IReadOnlyCollection<string> keys, CancellationToken ct);
}
