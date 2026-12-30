using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Los textos son del pedido. La baja retira la identidad en todos sus períodos y frena nuevas salidas.</summary>
internal sealed class HelpdeskMessageRepository(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskMessageRepository
{
    public void Add(HelpdeskMessage message)
    {
        db.RequireTransaction();
        db.Add(message);
    }

    public Task ForgetAuthorAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return db.Set<HelpdeskMessage>()
            .Where(row => row.TenantId == tenantId && row.AuthorId == userId)
            .ExecuteUpdateAsync(update => update
                .SetProperty(row => row.AuthorId, (Guid?)null)
                .SetProperty(row => row.AuthorPeriodId, (Guid?)null)
                .SetProperty(row => row.DeliveryState, row => row.DeliveryState == HelpdeskDeliveryState.Delivered
                    ? HelpdeskDeliveryState.Delivered : HelpdeskDeliveryState.Stopped), ct);
    }
}
