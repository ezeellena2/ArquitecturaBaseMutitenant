using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Solo referencias. La cuenta que vuelve o suma su correo puede atender en más de una organización.</summary>
internal sealed class WhatsAppWaitingRecipientObserver(IMessageQueue queue) : INoticeRecipientObserver
{
    public async Task OnRecipientsChangedAsync(NoticeRecipientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (var accountId in change.UserIds)
            await queue.SendAsync(new RecheckWhatsAppWaitingNotices(AccountId: accountId), ct);
        foreach (var id in change.OrganizationIds)
            await queue.SendAsync(new RecheckWhatsAppWaitingNotices(OrganizationId: id), ct);
    }
}
