using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Deja la señal de «Chats esperando» en la transacción de cada cambio que puede darle a un equipo quién lo reciba. Lleva solo referencias:
/// la cuenta que vuelve o suma su correo puede atender en más de una organización.
/// </summary>
internal sealed class WhatsAppWaitingRecipientObserver(IMessageQueue queue) : INoticeRecipientObserver
{
    public async Task OnRecipientsChangedAsync(NoticeRecipientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (var accountId in change.UserIds)
            await queue.SendAsync(new RecheckWhatsAppWaitingNotices(AccountId: accountId), ct);
        foreach (var id in change.OrganizationIds)
            await queue.SendAsync(new RecheckWhatsAppWaitingNotices(OrganizationId: id), ct);
        // El rol se edita dentro de su organización. Lo que todavía no vence conserva su señal: alcanza con mirar lo vencido.
        foreach (var id in change.RoleOrganizationIds)
            await queue.SendAsync(new CheckWhatsAppWaitingNotices(TenantId: id), ct);
    }
}
