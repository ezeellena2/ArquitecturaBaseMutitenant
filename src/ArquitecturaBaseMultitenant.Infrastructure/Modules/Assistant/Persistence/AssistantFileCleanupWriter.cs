using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

/// <summary>
/// Anota los archivos de una conversación, o de todas las de una cuenta, en la misma transacción que las borra: si el almacén no responde,
/// igual queda qué sacar.
/// </summary>
internal static class AssistantFileCleanupWriter
{
    /// <summary>
    /// Al salir, suelta de una vez todos los adjuntos, también los que protegen un mensaje con RESTRICT. La limpieza recibe
    /// únicamente la clave técnica y el identificador que ya tenía el archivo, igual que al borrar una conversación.
    /// </summary>
    internal static async Task<bool> ReleaseOwnedAsync(ApplicationDbContext db, Guid owner, Guid tenantId, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH released AS (
                DELETE FROM tenant."AssistantAttachments" AS file USING tenant."AssistantConversations" AS conversation
                WHERE conversation."TenantId" = {tenantId} AND conversation."OwnerUserId" = {owner}
                  AND file."TenantId" = conversation."TenantId" AND file."ConversationId" = conversation."Id"
                RETURNING file."TenantId", file."Id", file."StorageKey")
            INSERT INTO tenant."AssistantFileCleanups" ("TenantId", "Id", "OwnerUserId", "StorageKey", "CreatedAtUtc")
            SELECT "TenantId", "Id", {owner}, "StorageKey", {nowUtc} FROM released
            ON CONFLICT ("TenantId", "Id") DO NOTHING
            """, ct) > 0;
    }

    /// <summary>
    /// Sin <paramref name="conversationId"/>, los de todas las conversaciones de la cuenta. Lee cada tabla una vez: quien usó el Asistente por
    /// años tiene miles. Falso si no había archivos.
    /// </summary>
    internal static async Task<bool> StageAsync(ApplicationDbContext db, Guid owner, Guid? conversationId, bool platform, DateTime nowUtc, CancellationToken ct)
    {
        db.RequireTransaction();
        if (platform)
        {
            var owned = db.Set<PlatformAssistantAttachment>().Where(row =>
                db.Set<PlatformAssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner));
            if (conversationId is { } only) owned = owned.Where(row => row.ConversationId == only);
            var files = await owned.ToArrayAsync(ct);
            var cleanups = db.Set<PlatformAssistantFileCleanup>();
            var staged = await StagedAsync(files, cleanups.Local.Select(row => row.Id), cleanups.Select(row => row.Id), ct);
            cleanups.AddRange(files.Where(file => !staged.Contains(file.Id))
                .Select(file => PlatformAssistantFileCleanup.Create(file.Id, owner, file.StorageKey, nowUtc)));
            return files.Length > 0;
        }
        else
        {
            var owned = db.Set<AssistantAttachment>().Where(row => db.Set<AssistantConversation>().Any(parent =>
                parent.Id == row.ConversationId && parent.TenantId == row.TenantId && parent.OwnerUserId == owner));
            if (conversationId is { } only) owned = owned.Where(row => row.ConversationId == only);
            var files = await owned.ToArrayAsync(ct);
            var cleanups = db.Set<AssistantFileCleanup>();
            var staged = await StagedAsync(files, cleanups.Local.Select(row => row.Id), cleanups.Select(row => row.Id), ct);
            cleanups.AddRange(files.Where(file => !staged.Contains(file.Id))
                .Select(file => AssistantFileCleanup.Create(file.Id, owner, file.StorageKey, nowUtc)));
            return files.Length > 0;
        }
    }

    /// <summary>Los que ya se habían soltado, en esta transacción o antes: conservan su anotación.</summary>
    private static async Task<HashSet<Guid>> StagedAsync(AssistantAttachmentBase[] files, IEnumerable<Guid> pending, IQueryable<Guid> saved,
        CancellationToken ct)
    {
        if (files.Length == 0) return [];
        var ids = files.Select(file => file.Id).ToArray();
        return [.. pending, .. await saved.Where(id => ids.Contains(id)).ToArrayAsync(ct)];
    }
}
