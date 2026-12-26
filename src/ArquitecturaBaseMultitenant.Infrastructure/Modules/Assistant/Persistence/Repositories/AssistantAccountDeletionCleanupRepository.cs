using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>
/// Limpia las conversaciones al terminar una membresía. En la baja de la cuenta también retira los datos globales y anonimiza el gasto.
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

    public async Task<IReadOnlyList<AssistantTurnWork>> LockMembershipWorksAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        db.RequireTransaction();
        // Los escritores toman FOR SHARE sobre esta cuenta antes de revalidar el acceso. Quien llegue después verá la salida.
        await db.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM identity."AspNetUsers" WHERE "Id" = {userId} ORDER BY "Id" FOR UPDATE
            """).SingleAsync(ct);
        return await db.Set<AssistantTurnWork>().FromSql($"""
            SELECT * FROM platform."AssistantTurnWorks"
            WHERE "OwnerUserId" = {userId} AND "ScopeTenantId" = {tenantId} AND "Status" IN ('Pending', 'Running')
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
    }

    public async Task ClearOwnedSnapshotsAsync(Guid userId, Guid tenantId, CancellationToken ct)
    {
        db.RequireTransaction();
        // Primero el índice, igual que la retención. La clave técnica sobrevive al borrado de su respuesta.
        var ids = await db.Set<AssistantDurableOperation>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.OwnerUserId == userId && row.SnapshotJson != null)
            .Select(row => row.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return;
        await AssistantSnapshotRetentionWriter.LockIndicesAsync(db, ids, ct);
        await db.Database.ExecuteSqlInterpolatedAsync($$"""
            UPDATE tenant."AssistantDurableOperations"
            SET "SnapshotJson" = NULL, "QuickKey" = NULL, "SubjectUserIds" = '{}'
            WHERE "TenantId" = {{tenantId}} AND "OwnerUserId" = {{userId}} AND "Id" = ANY({{ids}});
            DELETE FROM platform."AssistantSnapshotRetentionIndices"
            WHERE "ScopeTenantId" = {{tenantId}} AND "OperationId" = ANY({{ids}})
            """, ct);
    }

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

    public async Task<bool> RemoveConversationsAsync(Guid userId, Guid tenantId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var released = await AssistantFileCleanupWriter.ReleaseOwnedAsync(db, userId, tenantId, nowUtc, ct);
        // Grabaciones y adjuntos ya no apuntan a la conversación ni a sus mensajes. El resto se borra en cascada.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM tenant."AssistantConversations" WHERE "TenantId" = {tenantId} AND "OwnerUserId" = {userId}
            """, ct);
        return released;
    }

    public async Task<bool> RemovePrivateContentAsync(Guid userId, Guid tenantId, DateTime nowUtc, CancellationToken ct)
    {
        var released = await RemoveConversationsAsync(userId, tenantId, nowUtc, ct);
        db.RemoveRange(await db.Set<AssistantUsageFact>().Where(row => row.UserId == userId && row.TenantId == tenantId).ToArrayAsync(ct));
        db.RemoveRange(await db.Set<AssistantOwnKeyDailyQuota>().Where(row => row.UserId == userId && row.TenantId == tenantId).ToArrayAsync(ct));
        return released;
    }
    public async Task<bool> RemoveGlobalContentAsync(Guid userId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        var released = await AssistantFileCleanupWriter.StageAsync(db, userId, conversationId: null, true, nowUtc, ct);
        db.RemoveRange(await db.Set<PlatformAssistantConversation>().Where(row => row.OwnerUserId == userId).ToArrayAsync(ct));
        db.RemoveRange(await db.Set<AssistantNoticeAcceptance>().Where(row => row.OwnerUserId == userId).ToArrayAsync(ct));
        db.RemoveRange(await db.Set<AssistantPlatformKeyDailyQuota>().Where(row => row.UserId == userId).ToArrayAsync(ct));
        return released;
    }
}
