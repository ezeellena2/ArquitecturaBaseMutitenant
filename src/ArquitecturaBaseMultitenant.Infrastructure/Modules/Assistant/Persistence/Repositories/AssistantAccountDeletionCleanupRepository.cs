using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>
/// Bloquea, lee y borra lo que una cuenta dejó en el Asistente cuando se cumple su baja, en cada organización y fuera de ellas.
/// </summary>
internal sealed class AssistantAccountDeletionCleanupRepository(ApplicationDbContext db) : IAssistantAccountDeletionCleanupRepository
{
    public void RequireTransaction() => db.RequireTransaction();
    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsCitingAsync(Guid userId, CancellationToken ct) =>
        await db.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_assistant_tenants_citing_account({userId}) AS id""").ToArrayAsync(ct);
    public async Task<IReadOnlyList<AssistantTurnWork>> ListActiveWorksAsync(Guid userId, CancellationToken ct) =>
        await db.Set<AssistantTurnWork>().Where(row => row.OwnerUserId == userId &&
            (row.Status == AssistantTurnStatus.Pending || row.Status == AssistantTurnStatus.Running)).ToArrayAsync(ct);

    public async Task LockWorksAsync(Guid userId, Guid? tenantId, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.Database.SqlQuery<int>($"""
            SELECT count(*)::int AS "Value" FROM (
                SELECT 1 FROM platform."AssistantTurnWorks"
                WHERE "OwnerUserId" = {userId} AND "ScopeTenantId" IS NOT DISTINCT FROM {tenantId}
                ORDER BY "Id" FOR UPDATE) AS works
            """).SingleAsync(ct);
    }

    public async Task RemoveWorksAsync(Guid userId, Guid? tenantId, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM platform."AssistantTurnWorks" WHERE "OwnerUserId" = {userId} AND "ScopeTenantId" IS NOT DISTINCT FROM {tenantId}
            """, ct);
    }

    public async Task LockFinanceAsync(Guid userId, Guid? tenantId, CancellationToken ct)
    {
        var keys = new List<string> { AssistantLockKeys.AccountFinance(userId) };
        if (tenantId is { } id)
        {
            keys.Add(AssistantLockKeys.Budget(id));
            if (await db.Tenants.AsNoTracking().AnyAsync(row => row.Id == id && row.Kind == Domain.Tenancy.TenantKind.Personal, ct))
                keys.Add(AssistantLockKeys.PersonalBudget);
        }
        await db.AcquireAdvisoryLocksAsync(keys, ct);
    }
    public async Task<IReadOnlyList<AssistantFinancialOperation>> ListOpenFinancialOperationsAsync(Guid userId, Guid? tenantId, CancellationToken ct) =>
        await db.Set<AssistantFinancialOperation>().Where(row => row.UserId == userId && row.ScopeTenantId == tenantId
            && row.State != AssistantFinancialState.Completed && row.State != AssistantFinancialState.Released).ToArrayAsync(ct);

    public async Task AnonymizeClosedFinancialOperationsAsync(Guid userId, Guid? tenantId, Guid accountingIdentity, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE platform."AssistantFinancialOperations"
            SET "ContentDeleted" = TRUE, "UserId" = {accountingIdentity}, "ScopeTenantId" = CASE WHEN "Access" = 'Business' THEN "ScopeTenantId" END
            WHERE "UserId" = {userId} AND "ScopeTenantId" IS NOT DISTINCT FROM {tenantId} AND "State" IN ('Completed', 'Released')
            """, ct);
    }

    public async Task<bool> RemovePrivateContentAsync(Guid userId, Guid tenantId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var conversations = await db.Set<AssistantConversation>().Where(row => row.OwnerUserId == userId && row.TenantId == tenantId).ToArrayAsync(ct);
        var released = false;
        foreach (var row in conversations) released |= await AssistantFileCleanupWriter.StageAsync(db, userId, row.Id, false, nowUtc, ct);
        db.RemoveRange(conversations);
        db.RemoveRange(await db.Set<AssistantUsageFact>().Where(row => row.UserId == userId && row.TenantId == tenantId).ToArrayAsync(ct));
        db.RemoveRange(await db.Set<AssistantOwnKeyDailyQuota>().Where(row => row.UserId == userId && row.TenantId == tenantId).ToArrayAsync(ct));
        return released;
    }
    public async Task<bool> RemoveGlobalContentAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var conversations = await db.Set<PlatformAssistantConversation>().Where(row => row.OwnerUserId == userId).ToArrayAsync(ct);
        var released = false;
        foreach (var row in conversations) released |= await AssistantFileCleanupWriter.StageAsync(db, userId, row.Id, true, nowUtc, ct);
        db.RemoveRange(conversations);
        db.RemoveRange(await db.Set<AssistantNoticeAcceptance>().Where(row => row.OwnerUserId == userId).ToArrayAsync(ct));
        db.RemoveRange(await db.Set<AssistantPlatformKeyDailyQuota>().Where(row => row.UserId == userId).ToArrayAsync(ct));
        return released;
    }
}
