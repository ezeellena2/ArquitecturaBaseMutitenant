using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La clave y la versión del pedido no autorizan a editar la fila de otra organización.</summary>
internal sealed class OrganizationModuleRequestRepository(ApplicationDbContext context, ITenantContext tenant)
    : IOrganizationModuleRequestRepository
{
    public Task LockOfferAsync(string key, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.ModuleOffer(key)], ct);

    public Task<ModuleRequest?> FindForUpdateAsync(Guid id, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.ModuleRequests.SingleOrDefaultAsync(
            row => row.TenantId == tenant.RequiredTenantId && row.Id == id, ct);
    }

    public void Add(ModuleRequest row)
    {
        context.RequireTransaction();
        if (row.TenantId != tenant.RequiredTenantId) throw new InvalidOperationException("A request must match the active organization.");
        context.ModuleRequests.Add(row);
    }

    public void MarkUpdated(ModuleRequest row, uint expectedVersion)
    {
        context.RequireTransaction();
        if (row.TenantId != tenant.RequiredTenantId) throw new InvalidOperationException("A request must match the active organization.");
        context.Entry(row).Property(item => item.Version).OriginalValue = expectedVersion;
    }
}
