using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La tabla es global y no tiene RLS: cada lectura compara la organización, también cuando es nula.</summary>
internal sealed class WorkCaseFollowUpRepository(ApplicationDbContext context) : IWorkCaseFollowUpRepository
{
    public Task LockAsync(Guid caseId, CancellationToken ct) => context.AcquireAdvisoryLocksAsync(["work-case:" + caseId.ToString("N")], ct);

    public Task<WorkCaseFollowUp?> FindAsync(Guid? tenantId, string functionKey, Guid caseId, CancellationToken ct) =>
        context.Set<WorkCaseFollowUp>().SingleOrDefaultAsync(row => row.CaseId == caseId && row.FunctionKey == functionKey
            && row.OrganizationId == tenantId, ct);

    public void Add(WorkCaseFollowUp followUp)
    {
        context.RequireTransaction();
        context.Set<WorkCaseFollowUp>().Add(followUp);
    }

    public async Task<IReadOnlyList<Guid>> ListResolvedAsync(Guid? tenantId, DateTime sinceUtc, CancellationToken ct) =>
        await context.Set<WorkCaseFollowUp>().AsNoTracking()
            .Where(row => row.OrganizationId == tenantId && row.ResolvedAtUtc != null && row.UpdatedAtUtc >= sinceUtc)
            .Select(row => row.CaseId).ToListAsync(ct);

    public Task<Guid?> FindHolderAsync(Guid takenEventId, CancellationToken ct) =>
        context.SecurityEvents.AsNoTracking().Where(row => row.Id == takenEventId).Select(row => (Guid?)row.ActorId).SingleOrDefaultAsync(ct);

    public Task<WorkScopeOpeningRow?> FindOpeningAsync(Guid eventId, CancellationToken ct) =>
        context.SecurityEvents.AsNoTracking()
            .Where(row => row.Id == eventId && (row.Type == SecurityEventType.PlatformTenantEntered || row.Type == SecurityEventType.PlatformWorkInspected))
            .Select(row => new WorkScopeOpeningRow(row.Id, row.ActorId, row.TargetTenantId, row.OccurredAtUtc)).SingleOrDefaultAsync(ct);

    public Task DeleteExpiredAsync(DateTime beforeUtc, int batchSize, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM platform."WorkCaseFollowUps" WHERE "Id" IN (
                SELECT "Id" FROM platform."WorkCaseFollowUps" WHERE "UpdatedAtUtc" < {beforeUtc}
                ORDER BY "UpdatedAtUtc", "Id" LIMIT {batchSize} FOR UPDATE SKIP LOCKED)
            """, ct);
    }
}
