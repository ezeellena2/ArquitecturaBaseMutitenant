using ArquitecturaBaseMultitenant.Application.Models.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Solo las revisiones indicadas por la cobertura y las excepciones de la organización autorizada.</summary>
public interface IModuleLimitDataReader
{
    Task<IReadOnlyList<ModulePriceRow>> ListPricesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct);
    Task<IReadOnlyList<ModuleOverrideRow>> ListOverridesAsync(Guid organizationId, IReadOnlyCollection<string> keys, CancellationToken ct);
}
