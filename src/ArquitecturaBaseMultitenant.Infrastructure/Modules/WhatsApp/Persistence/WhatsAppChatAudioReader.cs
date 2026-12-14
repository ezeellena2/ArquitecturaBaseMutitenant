using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppChatAudioReader(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppChatAudioReader
{
    public Task<WhatsAppChatAudioSourceRow?> FindForTranscriptionAsync(Guid chatId, Guid messageId, DateTime beforeUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return (from chat in db.Set<WhatsAppChat>().AsNoTracking()
                from message in db.Set<WhatsAppChatMessage>().AsNoTracking()
                from link in db.Set<WhatsAppChatFile>().AsNoTracking()
                where chat.TenantId == tenantId && chat.Id == chatId && chat.AssistantTeamMenuOutboxId == null &&
                    message.TenantId == tenantId && message.ChatId == chatId
                    && message.Id == messageId && message.Direction == WhatsAppMessageDirection.Inbound
                    && message.MediaKind == WhatsAppMediaKind.Audio && message.CreatedAtUtc > beforeUtc
                    && message.Transcript == null && message.TranscriptionFailed == null
                    && link.TenantId == tenantId && link.ChatId == chatId && link.MessageId == messageId
                    && link.State != WhatsAppChatFileLinkState.Pending && link.State != WhatsAppChatFileLinkState.Retrying
                select new WhatsAppChatAudioSourceRow(chat.ChannelId, link.Id, link.FileId))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<bool> IsLatestInboundAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var latest = await db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId
                && message.ChatId == chatId && message.Direction == WhatsAppMessageDirection.Inbound)
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id)
            .Select(message => (Guid?)message.Id).FirstOrDefaultAsync(ct);
        return latest == messageId;
    }

    public Task<Guid?> FindChatIdAsync(Guid messageId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<WhatsAppChatMessage>().AsNoTracking().Where(message => message.TenantId == tenantId && message.Id == messageId)
            .Select(message => (Guid?)message.ChatId).SingleOrDefaultAsync(ct);
    }
}
