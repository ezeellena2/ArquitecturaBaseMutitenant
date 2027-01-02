using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Serializa también la primera alta de una excepción, aun cuando no existe una fila que bloquear.</summary>
public interface ITenantLimitOverrideRepository
{
    Task<TenantLimitOverride?> FindForUpdateAsync(Guid tenantId, string key, CancellationToken ct);
    void Add(TenantLimitOverride row);
    void MarkUpdated(TenantLimitOverride row, uint version);
    void Remove(TenantLimitOverride row, uint version);
}
