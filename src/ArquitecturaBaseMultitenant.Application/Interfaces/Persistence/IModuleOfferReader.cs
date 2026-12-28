using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Solo para Plataforma. El catálogo instalado limita tanto las ofertas como los conteos.</summary>
public interface IModuleOfferReader
{
    Task<IReadOnlyDictionary<string, ModuleOfferRow>> ListAsync(IReadOnlyList<FeatureDefinition> modules,
        DateTime nowUtc, CancellationToken ct);
}
