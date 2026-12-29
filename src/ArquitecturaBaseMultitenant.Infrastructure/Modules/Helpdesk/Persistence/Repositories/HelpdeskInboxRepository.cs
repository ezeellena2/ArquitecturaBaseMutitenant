using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Lee el origen en su ámbito y bloquea la publicación incluso antes de existir la primera fila central.</summary>
internal sealed class HelpdeskInboxRepository(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskInboxRepository
{
    public Task<HelpdeskRequest?> ReadRequestAsync(Guid id, CancellationToken ct)
    {
        var organization = tenant.RequiredTenantId;
        return context.Set<HelpdeskRequest>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == organization && row.Id == id, ct);
    }

    public async Task<HelpdeskTicket?> LockAsync(Guid id, CancellationToken ct)
    {
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "helpdesk-inbox", id)], ct);
        return await context.Set<HelpdeskTicket>().SingleOrDefaultAsync(row => row.Id == id, ct);
    }

    public void Add(HelpdeskTicket ticket) => context.Set<HelpdeskTicket>().Add(ticket);
}
