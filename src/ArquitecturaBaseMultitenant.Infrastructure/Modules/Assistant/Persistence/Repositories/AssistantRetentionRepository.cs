using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantRetentionRepository(ApplicationDbContext db, ITenantContext tenant) : IAssistantRetentionRepository
{
    public async Task<IReadOnlyList<Guid>> ListTenantIdsAsync(CancellationToken ct) => await db.Tenants.AsNoTracking().OrderBy(row => row.Id).Select(row => row.Id).ToArrayAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime cutoffUtc, DateTime unboundBeforeUtc, CancellationToken ct) =>
        await db.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_assistant_tenants_with_due_retention({cutoffUtc}, {unboundBeforeUtc}) AS id""")
            .ToArrayAsync(ct);
    public async Task<int> RetentionDaysAsync(CancellationToken ct) =>
        await db.Set<AssistantPlatformSettings>().AsNoTracking().Select(row => (int?)row.RetentionDays).SingleOrDefaultAsync(ct) ?? AssistantFeature.DefaultRetentionDays;

    public async Task<IReadOnlyList<AssistantConversationRetentionRow>> ListExpiredAsync(DateTime cutoffUtc, Guid? after, CancellationToken ct)
    {
        if (tenant.TenantId is { } tenantId)
            return await db.Set<AssistantConversation>().AsNoTracking().Where(row => row.TenantId == tenantId && !row.IsSaved && row.Activity.LastActivityAtUtc <= cutoffUtc &&
                (after == null || row.Id.CompareTo(after.Value) > 0)).OrderBy(row => row.Id).Take(100)
                .Select(row => new AssistantConversationRetentionRow(row.Id, row.OwnerUserId, row.Access)).ToArrayAsync(ct);
        return await db.Set<PlatformAssistantConversation>().AsNoTracking().Where(row => !row.IsSaved && row.Activity.LastActivityAtUtc <= cutoffUtc &&
            (after == null || row.Id.CompareTo(after.Value) > 0)).OrderBy(row => row.Id).Take(100)
            .Select(row => new AssistantConversationRetentionRow(row.Id, row.OwnerUserId, Access.Platform)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<AssistantFileCleanupRow>> ListCleanupAsync(RetentionCursor? after, CancellationToken ct)
    {
        if (tenant.TenantId is { } tenantId)
        {
            var files = after is null ? db.Set<AssistantFileCleanup>().AsNoTracking()
                : db.Set<AssistantFileCleanup>().FromSqlInterpolated($"""
                    SELECT * FROM tenant."AssistantFileCleanups"
                    WHERE "TenantId" = {tenantId} AND ("CreatedAtUtc", "Id") > ({after.AtUtc}, {after.Id})
                    """).AsNoTracking();
            return await files.Where(row => row.TenantId == tenantId).OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id)
                .Take(100).Select(row => new AssistantFileCleanupRow(row.Id, row.StorageKey, row.CreatedAtUtc)).ToArrayAsync(ct);
        }

        var platform = after is null ? db.Set<PlatformAssistantFileCleanup>().AsNoTracking()
            : db.Set<PlatformAssistantFileCleanup>().FromSqlInterpolated($"""
                SELECT * FROM platform."PlatformAssistantFileCleanups"
                WHERE ("CreatedAtUtc", "Id") > ({after.AtUtc}, {after.Id})
                """).AsNoTracking();
        return await platform.OrderBy(row => row.CreatedAtUtc).ThenBy(row => row.Id)
            .Take(100).Select(row => new AssistantFileCleanupRow(row.Id, row.StorageKey, row.CreatedAtUtc)).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<AssistantUnboundAttachmentRetentionRow>> ListUnboundAttachmentsAsync(DateTime createdBeforeUtc, Guid? after,
        CancellationToken ct)
    {
        // IX_AssistantAttachments_Unconfirmed e IX_PlatformAssistantAttachments_Unconfirmed: solo los sin mensaje, por su fecha.
        if (tenant.TenantId is { } tenantId)
            return await db.Set<AssistantAttachment>().AsNoTracking()
                .Where(row => row.TenantId == tenantId && row.MessageId == null && row.CreatedAtUtc < createdBeforeUtc &&
                    (after == null || row.Id.CompareTo(after.Value) > 0))
                .Join(db.Set<AssistantConversation>(), row => new { row.TenantId, row.ConversationId },
                    parent => new { parent.TenantId, ConversationId = parent.Id },
                    (row, parent) => new { row.Id, row.ConversationId, parent.OwnerUserId, parent.Access })
                .OrderBy(row => row.Id).Take(100)
                .Select(row => new AssistantUnboundAttachmentRetentionRow(row.Id, row.ConversationId, row.OwnerUserId, row.Access)).ToArrayAsync(ct);
        return await db.Set<PlatformAssistantAttachment>().AsNoTracking()
            .Where(row => row.MessageId == null && row.CreatedAtUtc < createdBeforeUtc && (after == null || row.Id.CompareTo(after.Value) > 0))
            .Join(db.Set<PlatformAssistantConversation>(), row => row.ConversationId, parent => parent.Id,
                (row, parent) => new { row.Id, row.ConversationId, parent.OwnerUserId })
            .OrderBy(row => row.Id).Take(100)
            .Select(row => new AssistantUnboundAttachmentRetentionRow(row.Id, row.ConversationId, row.OwnerUserId, Access.Platform)).ToArrayAsync(ct);
    }

    public async Task RemoveCleanupAsync(Guid id, CancellationToken ct)
    {
        db.RequireTransaction();
        if (tenant.TenantId is { } tenantId)
        {
            var row = await db.Set<AssistantFileCleanup>().SingleOrDefaultAsync(value => value.Id == id && value.TenantId == tenantId, ct);
            if (row is not null) db.Remove(row);
        }
        else
        {
            var row = await db.Set<PlatformAssistantFileCleanup>().SingleOrDefaultAsync(value => value.Id == id, ct);
            if (row is not null) db.Remove(row);
        }
    }

    public async Task<IReadOnlyList<string>> ListReferencedStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(storageKeys);
        if (storageKeys.Count == 0) return [];
        string[] keys = storageKeys as string[] ?? [.. storageKeys];
        return tenant.TenantId is { } tenantId
            ? await db.Set<AssistantAttachment>().AsNoTracking()
                .Where(row => row.TenantId == tenantId && keys.Contains(row.StorageKey))
                .Select(row => row.StorageKey).Distinct().ToArrayAsync(ct)
            : await db.Set<PlatformAssistantAttachment>().AsNoTracking()
                .Where(row => keys.Contains(row.StorageKey))
                .Select(row => row.StorageKey).Distinct().ToArrayAsync(ct);
    }
}
