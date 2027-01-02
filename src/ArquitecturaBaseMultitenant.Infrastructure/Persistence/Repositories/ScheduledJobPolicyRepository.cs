using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>El bloqueo es consultivo porque el primer cambio de un trabajo todavía no tiene una fila que bloquear.</summary>
internal sealed class ScheduledJobPolicyRepository(ApplicationDbContext context) : IScheduledJobPolicyRepository
{
    public Task LockAsync(string jobId, CancellationToken ct) => context.AcquireAdvisoryLocksAsync(["scheduled-job-policy:" + jobId], ct);

    public Task<ScheduledJobPolicy?> GetAsync(string jobId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<ScheduledJobPolicy>().SingleOrDefaultAsync(policy => policy.JobId == jobId, ct);
    }

    public void Add(ScheduledJobPolicy policy)
    {
        context.RequireTransaction();
        context.Set<ScheduledJobPolicy>().Add(policy);
    }

    public async Task<IReadOnlyList<ScheduledJobPolicy>> ListAsync(CancellationToken ct) =>
        await context.Set<ScheduledJobPolicy>().AsNoTracking().ToListAsync(ct);
}
