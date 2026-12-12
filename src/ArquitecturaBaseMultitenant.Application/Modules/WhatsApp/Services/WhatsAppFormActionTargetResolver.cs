using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Verifica la identidad del destinatario antes de que un aviso pase al transporte.</summary>
public sealed class WhatsAppFormActionTargetResolver(IUserLookup accounts, IMemberNoticeReader members)
{
    public async Task<bool> MatchesAsync(WhatsAppChat chat, StructuredRecipient recipient, CancellationToken ct)
    {
        if (recipient.ContactId is { } contact)
            return chat.Inbox == WhatsAppInbox.Customers && chat.CustomerId == contact;
        return recipient.UserId is { } account && chat.Inbox == WhatsAppInbox.Internal && chat.MemberUserId == account
            && await VerifiedAccountAsync(chat, ct) == account
            && (await members.ListNoticeRecipientsAsync([account], ct)).Count != 0;
    }

    public Task<Guid?> VerifiedAccountAsync(WhatsAppChat chat, CancellationToken ct) =>
        accounts.FindVerifiedUserIdAsync(LoginMethodType.Phone, chat.WaId, ct);
}
