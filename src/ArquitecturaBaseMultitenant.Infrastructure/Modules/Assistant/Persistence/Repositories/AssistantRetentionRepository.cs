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
        // Dos avisos del mismo alcance pueden coincidir: el segundo espera al primero, no encuentra la fila y sigue.
        if (tenant.TenantId is { } tenantId)
        {
            db.RemoveRange(await db.Set<AssistantFileCleanup>().FromSqlInterpolated($"""
                SELECT * FROM tenant."AssistantFileCleanups" WHERE "TenantId" = {tenantId} AND "Id" = {id} FOR UPDATE
                """).ToArrayAsync(ct));
        }
        else
        {
            db.RemoveRange(await db.Set<PlatformAssistantFileCleanup>().FromSqlInterpolated($"""
                SELECT * FROM platform."PlatformAssistantFileCleanups" WHERE "Id" = {id} FOR UPDATE
                """).ToArrayAsync(ct));
        }
    }

    public async Task<IReadOnlyList<string>> ListReferencedStorageKeysAsync(IReadOnlyCollection<string> storageKeys, CancellationToken ct)
    {
        string[] keys = [.. storageKeys];
        return keys.Length == 0 ? [] : await db.Database.SqlQuery<string>(
            $"""SELECT key AS "Value" FROM tenant.list_referenced_assistant_files({keys}) AS key""").ToArrayAsync(ct);
    }
}
