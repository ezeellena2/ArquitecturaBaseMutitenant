using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lo que hace Plataforma y les cambia algo a las difusiones (trabajo 12): reactivar una organización suspendida, que las tenía en pausa, y
/// acortar la vigencia, que adelanta el cierre de todas las abiertas.
/// </summary>
internal sealed class WhatsAppBroadcastPlatformObserver(WhatsAppBroadcastTriggerIssuer triggers, IMessageQueue queue)
    : INoticeRecipientObserver, IOutboxValidityObserver
{
    public async Task OnRecipientsChangedAsync(NoticeRecipientChange change, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(change);
        foreach (var organizationId in change.OrganizationIds) await triggers.RecheckAsync(organizationId, ct);
    }

    public Task OnValidityShortenedAsync(OutboxValidityCategory category, CancellationToken cancellationToken) =>
        category == OutboxValidityCategory.Broadcasts
            ? queue.SendAsync(new RecheckWhatsAppBroadcasts(), cancellationToken)
            : Task.CompletedTask;
}
