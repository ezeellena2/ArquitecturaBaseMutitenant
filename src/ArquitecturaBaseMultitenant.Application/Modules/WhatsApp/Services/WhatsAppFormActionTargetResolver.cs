using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Verifica la identidad del destinatario antes de que un aviso pase al transporte.</summary>
public sealed class WhatsAppFormActionTargetResolver(IUserLookup accounts, IMemberNoticeReader members)
{
    internal Task<bool> MatchesAsync(WhatsAppChat chat, StructuredRecipient recipient, CancellationToken ct) =>
        MatchesAsync(chat.Inbox, chat.WaId, chat.CustomerId, chat.MemberUserId, recipient, ct);

    public Task<bool> MatchesAsync(WhatsAppFormActionChatRow chat, StructuredRecipient recipient, CancellationToken ct) =>
        MatchesAsync(chat.Inbox, chat.WaId, chat.CustomerId, chat.MemberUserId, recipient, ct);

    private async Task<bool> MatchesAsync(WhatsAppInbox inbox, string waId, Guid? customerId, Guid? memberUserId,
        StructuredRecipient recipient, CancellationToken ct)
    {
        if (recipient.ContactId is { } contact)
            return inbox == WhatsAppInbox.Customers && customerId == contact;
        return recipient.UserId is { } account && inbox == WhatsAppInbox.Internal && memberUserId == account
            && await VerifiedAccountAsync(waId, ct) == account
            && (await members.ListNoticeRecipientsAsync([account], ct)).Count != 0;
    }

    public Task<Guid?> VerifiedAccountAsync(string waId, CancellationToken ct) =>
        accounts.FindVerifiedUserIdAsync(LoginMethodType.Phone, waId, ct);
}
