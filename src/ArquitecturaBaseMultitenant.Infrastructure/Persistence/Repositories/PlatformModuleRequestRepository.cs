using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>El cierre y la ficha invalidan las decisiones abiertas antes de editar el derecho.</summary>
internal sealed class PlatformModuleRequestRepository(ApplicationDbContext context) : IPlatformModuleRequestRepository
{
    public Task<ModuleRequest?> GetForDecisionAsync(Guid id, Guid tenantId, string key, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.ModuleRequests.SingleOrDefaultAsync(row => row.Id == id && row.TenantId == tenantId && row.FeatureKey == key, ct);
    }

    public async Task<int> CancelPendingAsync(Guid tenantId, CancellationToken ct)
    {
        // La clave del cierre excluye también las altas. Hay a lo sumo un pendiente por módulo.
        var rows = await Pending(tenantId).ToArrayAsync(ct);
        foreach (var request in rows)
        {
            if (request.Cancel().IsFailure) throw new InvalidOperationException("A pending module request could not be canceled.");
        }
        return rows.Length;
    }

    public async Task TouchPendingAsync(Guid tenantId, string key, CancellationToken ct)
    {
        var request = await Pending(tenantId).SingleOrDefaultAsync(row => row.FeatureKey == key, ct);
        if (request is not null) context.Entry(request).Property(row => row.State).IsModified = true;
    }

    private IQueryable<ModuleRequest> Pending(Guid tenantId)
    {
        context.RequireTransaction();
        return context.ModuleRequests.Where(row => row.TenantId == tenantId && row.State == ModuleRequestState.Pending);
    }
}
