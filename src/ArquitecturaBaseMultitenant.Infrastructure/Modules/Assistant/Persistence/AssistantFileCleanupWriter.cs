using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;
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
            db.AddRange((await PendingAsync<PlatformAssistantFileCleanup>(db, files, ct))
                .Select(file => PlatformAssistantFileCleanup.Create(file.Id, owner, file.StorageKey, nowUtc)));
            return files.Length > 0;
        }
        else
        {
            var owned = db.Set<AssistantAttachment>().Where(row => db.Set<AssistantConversation>().Any(parent =>
                parent.Id == row.ConversationId && parent.TenantId == row.TenantId && parent.OwnerUserId == owner));
            if (conversationId is { } only) owned = owned.Where(row => row.ConversationId == only);
            var files = await owned.ToArrayAsync(ct);
            db.AddRange((await PendingAsync<AssistantFileCleanup>(db, files, ct))
                .Select(file => AssistantFileCleanup.Create(file.Id, owner, file.StorageKey, nowUtc)));
            return files.Length > 0;
        }
    }

    // El adjunto que ya se había soltado conserva su anotación.
    private static async Task<AssistantAttachmentBase[]> PendingAsync<TCleanup>(ApplicationDbContext db, AssistantAttachmentBase[] files,
        CancellationToken ct) where TCleanup : Entity
    {
        if (files.Length == 0) return [];
        var ids = files.Select(file => file.Id).ToArray();
        var staged = (await db.Set<TCleanup>().Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct))
            .Concat(db.Set<TCleanup>().Local.Select(row => row.Id)).ToHashSet();
        return [.. files.Where(file => !staged.Contains(file.Id))];
    }
}
