using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>
/// Con una sola base para todas las organizaciones no hay traslados: ninguna está en mantenimiento ni separada de sus datos. H02
/// de E10-H la reemplaza por la que lee la asignación de cada organización.
/// </summary>
internal sealed class SingleDatabaseTenantAvailability : ITenantAvailability
{
    public Task<TenantAvailability> GetAsync(Guid tenantId, CancellationToken cancellationToken) =>
        Task.FromResult(TenantAvailability.Always);
}
