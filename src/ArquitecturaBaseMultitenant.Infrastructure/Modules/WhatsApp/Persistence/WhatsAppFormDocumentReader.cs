using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFormDocumentReader(ApplicationDbContext db, ITenantContext tenant) : IWhatsAppFormDocumentReader
{
    public Task<WhatsAppDocumentConversationRow?> FindConversationAsync(Guid chatId, CancellationToken ct)
    {
        var organizationId = tenant.RequiredTenantId;
        return (from chat in db.Set<WhatsAppChat>().AsNoTracking()
                join channel in db.Set<WhatsAppChannel>().AsNoTracking() on chat.ChannelId equals channel.Id
                where chat.TenantId == organizationId && chat.Id == chatId && channel.OrganizationId == organizationId
                    && (chat.Inbox != WhatsAppInbox.Customers || db.Set<WhatsAppCustomer>().Any(customer => customer.TenantId == organizationId && customer.Id == chat.CustomerId))
                select new WhatsAppDocumentConversationRow(channel.Id, channel.CompanyId, chat.Inbox,
                    chat.CustomerId, chat.MemberUserId, chat.WaId)).SingleOrDefaultAsync(ct);
    }

    public Task<WhatsAppFormDocumentRow?> FindAsync(Guid chatId, Guid messageId, CancellationToken ct)
    {
        var organizationId = tenant.RequiredTenantId;
        return (from chat in db.Set<WhatsAppChat>().AsNoTracking()
                join channel in db.Set<WhatsAppChannel>().AsNoTracking() on chat.ChannelId equals channel.Id
                from message in db.Set<WhatsAppChatMessage>().AsNoTracking()
                from link in db.Set<WhatsAppChatFile>().AsNoTracking()
                where chat.TenantId == organizationId && chat.Id == chatId && channel.OrganizationId == organizationId
                    && message.TenantId == organizationId && message.ChatId == chatId && message.Id == messageId
                    && (chat.Inbox != WhatsAppInbox.Customers || db.Set<WhatsAppCustomer>().Any(customer => customer.TenantId == organizationId && customer.Id == chat.CustomerId))
                    && message.Direction == WhatsAppMessageDirection.Inbound
                    && (message.MediaKind == WhatsAppMediaKind.Document || message.MediaKind == WhatsAppMediaKind.Image)
                    && link.TenantId == organizationId && link.ChatId == chatId && link.MessageId == messageId
                    && link.State == WhatsAppChatFileLinkState.Stored && link.FileId != null
                select new WhatsAppFormDocumentRow(channel.Id, channel.CompanyId, link.FileId!.Value, message.CreatedAtUtc,
                    chat.Inbox, chat.CustomerId, chat.MemberUserId, chat.WaId, message.Text,
                    !db.Set<WhatsAppChatMessage>().Any(other => other.TenantId == organizationId && other.ChatId == chatId &&
                        other.Direction == WhatsAppMessageDirection.Inbound &&
                        (other.CreatedAtUtc > message.CreatedAtUtc ||
                            other.CreatedAtUtc == message.CreatedAtUtc && other.Id.CompareTo(message.Id) > 0)))).SingleOrDefaultAsync(ct);
    }
}
