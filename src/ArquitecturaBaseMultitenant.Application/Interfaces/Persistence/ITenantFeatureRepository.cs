using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Escritura global y transaccional de módulos por espacio, con versión.</summary>
public interface ITenantFeatureRepository
{
    /// <summary>Serializa las escrituras de un módulo de una organización, dentro de la transacción y antes de leer.</summary>
    Task LockAsync(Guid tenantId, string key, CancellationToken cancellationToken);
    /// <summary>La ficha y los pedidos toman juntas la clave del cierre y la del módulo, antes de leer.</summary>
    Task LockForChangeAsync(Guid tenantId, string key, CancellationToken cancellationToken);
    /// <summary>Una fila por origen, con la última edición primero y seguimiento para el guardado.</summary>
    Task<IReadOnlyList<TenantFeature>> ListForUpdateAsync(Guid tenantId, string key, CancellationToken cancellationToken);
    void Add(TenantFeature feature);
    void MarkUpdated(TenantFeature feature, uint? expectedVersion = null);
}
