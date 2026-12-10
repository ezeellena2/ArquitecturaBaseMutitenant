using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatFileRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppChatFileRepository
{
    public void Add(WhatsAppChatFileBase file)
    {
        context.RequireTransaction();
        switch (file)
        {
            case PlatformWhatsAppChatFile platform when tenant.TenantId is null:
                context.Set<PlatformWhatsAppChatFile>().Add(platform);
                break;
            case WhatsAppChatFile organization when tenant.TenantId is not null && tenant.TenantKind != TenantKind.Personal:
                context.Set<WhatsAppChatFile>().Add(organization);
                break;
            default:
                throw new InvalidOperationException("The active scope does not own this chat file.");
        }
    }

    public Task<WhatsAppChatMediaSource?> FindMediaAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        if (tenant.TenantKind == TenantKind.Personal) return Task.FromResult<WhatsAppChatMediaSource?>(null);
        return tenant.TenantId is { } tenantId
            ? (from file in context.Set<WhatsAppChatFile>().AsNoTracking()
               join chat in context.Set<WhatsAppChat>().AsNoTracking()
                   on new { file.TenantId, Id = file.ChatId } equals new { chat.TenantId, chat.Id }
               where file.TenantId == tenantId && file.ChatId == chatId && file.MessageId == messageId
                   && file.MetaMediaId != null && file.MediaType != null
               select new WhatsAppChatMediaSource(chat.ChannelId, file.MetaMediaId!, file.MediaType!, file.Sha256, file.DeclaredFileName))
                .SingleOrDefaultAsync(ct)
            : (from file in context.Set<PlatformWhatsAppChatFile>().AsNoTracking()
               join chat in context.Set<PlatformWhatsAppChat>().AsNoTracking() on file.ChatId equals chat.Id
               where file.ChatId == chatId && file.MessageId == messageId && file.MetaMediaId != null && file.MediaType != null
               select new WhatsAppChatMediaSource(chat.ChannelId, file.MetaMediaId!, file.MediaType!, file.Sha256, file.DeclaredFileName))
                .SingleOrDefaultAsync(ct);
    }

    public async Task<WhatsAppChatFileBase?> FindForUpdateAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (tenant.TenantKind == TenantKind.Personal) return null;
        if (tenant.TenantId is { } tenantId)
            return (await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles"
                WHERE "TenantId" = {tenantId} AND "ChatId" = {chatId} AND "MessageId" = {messageId}
                FOR UPDATE
                """).ToArrayAsync(ct)).SingleOrDefault();
        return (await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
            SELECT * FROM platform."PlatformWhatsAppChatFiles" WHERE "ChatId" = {chatId} AND "MessageId" = {messageId}
            FOR UPDATE
            """).ToArrayAsync(ct)).SingleOrDefault();
    }

    public void PersistClearedFileName(WhatsAppChatFileBase file)
    {
        context.RequireTransaction();
        // Un cifrado que el anillo ya no abre se materializa como null, pero también debe vaciarse en la base.
        context.Entry(file).Property(value => value.DeclaredFileName).IsModified = true;
    }

    public async Task<(int Count, IReadOnlyList<Guid> FileIds)> RemoveExpiredAsync(DateTime beforeUtc, int limit,
        CancellationToken ct)
    {
        context.RequireTransaction();
        if (tenant.TenantKind == TenantKind.Personal) return (0, []);
        if (tenant.TenantId is { } tenantId)
        {
            var rows = await context.Set<WhatsAppChatFile>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppChatFiles" WHERE "TenantId" = {tenantId} AND "CreatedAtUtc" <= {beforeUtc}
                ORDER BY "CreatedAtUtc", "MessageId" LIMIT {limit} FOR UPDATE SKIP LOCKED
                """).ToArrayAsync(ct);
            context.RemoveRange(rows);
            return (rows.Length, FileIds(rows));
        }

        var platformRows = await context.Set<PlatformWhatsAppChatFile>().FromSqlInterpolated($"""
            SELECT * FROM platform."PlatformWhatsAppChatFiles" WHERE "CreatedAtUtc" <= {beforeUtc}
            ORDER BY "CreatedAtUtc", "MessageId" LIMIT {limit} FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        context.RemoveRange(platformRows);
        return (platformRows.Length, FileIds(platformRows));
    }

    private static Guid[] FileIds(IEnumerable<WhatsAppChatFileBase> files) => [.. files.Select(file => file.FileId).OfType<Guid>()];
}
