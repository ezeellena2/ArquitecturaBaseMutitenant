using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Enlista cambios de WhatsApp dentro de su UoW. El aviso solo lleva el identificador y el alcance.</summary>
internal sealed class WhatsAppLiveNoticeIssuer(ILiveNoticeOutbox outbox, ITenantContext tenant, IWhatsAppConversationReader conversations)
{
    internal void Platform(Guid chatId) =>
        outbox.Add(LiveNoticeAddress.Platform, new LiveNotice(LiveNoticeKind.WhatsAppPlatform, chatId));

    internal void Personal(Guid accountId, Guid linkId) =>
        outbox.Add(LiveNoticeAddress.User(accountId), new LiveNotice(LiveNoticeKind.WhatsAppPersonal, linkId));

    internal void Inbound(WhatsAppChatBase chat, WhatsAppInboundChannel channel)
    {
        if (chat is PlatformWhatsAppChat && channel.OrganizationId is null)
        {
            Platform(chat.Id);
        }
        else if (chat is WhatsAppChat organization && organization.ChannelId == channel.Id
            && channel.OrganizationId is { } owner && owner == tenant.TenantId)
        {
            Organization(owner, organization.Id, organization.Inbox, channel.CompanyId);
        }
    }

    internal async Task ChatAsync(WhatsAppChatBase chat, CancellationToken ct)
    {
        if (chat is PlatformWhatsAppChat) Platform(chat.Id);
        else await OrganizationAsync([chat.Id], ct);
    }

    internal async Task OrganizationAsync(IReadOnlyCollection<Guid> chatIds, CancellationToken ct)
    {
        if (chatIds.Count == 0 || tenant.TenantId is not { } organizationId) return;
        foreach (var row in await conversations.ListLiveNoticeRoutesAsync(chatIds, ct))
            Organization(organizationId, row.ChatId, row.Inbox, row.CompanyId);
    }

    private void Organization(Guid organizationId, Guid chatId, WhatsAppInbox inbox, Guid? companyId) =>
        outbox.Add(LiveNoticeAddress.Tenant(organizationId), new LiveNotice(
            inbox == WhatsAppInbox.Internal ? LiveNoticeKind.WhatsAppInternal : LiveNoticeKind.WhatsAppCustomers, chatId, companyId));
}
