using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Serializa la oferta por clave, incluso antes de la primera alta.</summary>
public interface IModuleOfferRepository
{
    Task<ModuleOffer?> FindForUpdateAsync(string key, CancellationToken ct);
    void Add(ModuleOffer offer);
    void MarkUpdated(ModuleOffer offer, uint expectedVersion);
}
