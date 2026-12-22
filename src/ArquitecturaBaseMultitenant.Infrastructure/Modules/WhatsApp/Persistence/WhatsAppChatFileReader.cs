using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatFileReader(ApplicationDbContext context, ITenantContext tenant, TimeProvider clock,
    IWhatsAppChatRetentionPolicy retention) : IWhatsAppChatFileReader
{
    public async Task<WhatsAppDueChatMediaTargetsRow> FindDueChatMediaTargetsAsync(DateTime dueBeforeUtc, CancellationToken ct)
    {
        var rows = await context.Database.SqlQuery<Guid?>($"""
            SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_due_chat_media({dueBeforeUtc}) AS id
            UNION ALL
            SELECT NULL::uuid AS "Value" WHERE EXISTS (
                SELECT 1 FROM platform."PlatformWhatsAppChatFiles"
                WHERE "State" IN ('Pending', 'Retrying')
                    AND ("NextAttemptAtUtc" <= {dueBeforeUtc} OR "NextAttemptAtUtc" IS NULL AND "CreatedAtUtc" <= {dueBeforeUtc}))
            """).ToArrayAsync(ct);
        return new WhatsAppDueChatMediaTargetsRow([.. rows.OfType<Guid>()], rows.Any(row => row is null));
    }

    public Task<Guid?> FindChannelAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct) =>
        inbox is { } box
            ? BusinessChats(chatId).Where(chat => chat.Inbox == box).Select(chat => (Guid?)chat.ChannelId).SingleOrDefaultAsync(ct)
            : PlatformChats(chatId).Select(chat => (Guid?)chat.ChannelId).SingleOrDefaultAsync(ct);

    public async Task<WhatsAppInbox?> FindLinkedBusinessInboxAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        var cutoffUtc = await retention.CutoffUtcAsync(false, clock.GetUtcNow().UtcDateTime, ct);
        var tenantId = tenant.RequiredTenantId;
        var files = context.Set<WhatsAppChatFile>().AsNoTracking().Where(file => file.TenantId == tenantId);
        var messages = context.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.ChatId == target.ResourceId);
        return await (from chat in BusinessChats(target.ResourceId)
                      join file in StoredLinks(files, target) on chat.Id equals file.ChatId
                      join message in messages on file.MessageId equals message.Id
                      where chat.ChannelId == target.ParentId && file.CreatedAtUtc > cutoffUtc && message.CreatedAtUtc > cutoffUtc
                      select (WhatsAppInbox?)chat.Inbox).SingleOrDefaultAsync(ct);
    }

    public async Task<bool> ExistsPlatformLinkAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        var cutoffUtc = await retention.CutoffUtcAsync(true, clock.GetUtcNow().UtcDateTime, ct);
        var files = context.Set<PlatformWhatsAppChatFile>().AsNoTracking();
        var messages = context.Set<PlatformWhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.ChatId == target.ResourceId);
        return await (from chat in PlatformChats(target.ResourceId)
                      join file in StoredLinks(files, target) on chat.Id equals file.ChatId
                      join message in messages on file.MessageId equals message.Id
                      where chat.ChannelId == target.ParentId && file.CreatedAtUtc > cutoffUtc && message.CreatedAtUtc > cutoffUtc
                      select chat.Id).AnyAsync(ct);
    }

    private IQueryable<WhatsAppChat> BusinessChats(Guid chatId)
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<WhatsAppChat>().AsNoTracking().Where(chat => chat.TenantId == tenantId && chat.Id == chatId
            && context.Set<WhatsAppChannel>().Any(channel => channel.Id == chat.ChannelId && channel.OrganizationId == tenantId));
    }

    private IQueryable<PlatformWhatsAppChat> PlatformChats(Guid chatId) =>
        context.Set<PlatformWhatsAppChat>().AsNoTracking().Where(chat => chat.Id == chatId
            && context.Set<WhatsAppChannel>().Any(channel => channel.Id == chat.ChannelId && channel.OrganizationId == null));

    private static IQueryable<T> StoredLinks<T>(IQueryable<T> links, StoredFileReadTarget target) where T : WhatsAppChatFileBase =>
        links.Where(file => file.ChatId == target.ResourceId && file.FileId == target.FileId
            && file.State == WhatsAppChatFileLinkState.Stored);
}
