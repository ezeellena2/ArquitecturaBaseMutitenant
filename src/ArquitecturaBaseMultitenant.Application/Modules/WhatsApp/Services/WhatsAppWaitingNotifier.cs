using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Arma y encola el correo «Chats esperando» de un equipo (D6): uno por integrante que puede atender, a su correo principal, en su
/// cultura y zona, con la cantidad, hace cuánto espera el más viejo, la organización (o la plataforma) y el enlace a la
/// bandeja. Nunca lleva teléfonos ni textos de los chats. Devuelve cuántos encoló: ninguno si nadie del equipo puede recibirlo. Antes de
/// salir, cada uno vuelve a pasar por <see cref="WhatsAppWaitingDeliveryPolicy"/>.
/// </summary>
internal sealed class WhatsAppWaitingNotifier(WhatsAppWaitingNoticePolicy policy, IUserRepository users, IWhatsAppWaitingEmailRenderer renderer,
    IOutbox outbox, IPublicOrigin origin, ITenantReader tenants, ITenantContext tenant, IPlatformSettingsReader settings)
{
    private const string OrganizationInbox = "org/whatsapp/chats";
    private const string PlatformInbox = "plataforma/whatsapp";

    internal async Task<int> EnqueueAsync(WhatsAppTeamRow team, int waiting, TimeSpan oldestWaiting, bool platform,
        DateTime discardAfterUtc, CancellationToken ct)
    {
        var recipients = await policy.ListRecipientsAsync(team, platform, ct);
        if (recipients.Count == 0) return 0;
        var url = origin.Absolute(platform ? PlatformInbox : OrganizationInbox);
        // Las consultas de Plataforma son de la plataforma, que se nombra como la app de «Nombre y correos» (273).
        var place = platform ? (await settings.FindBrandingAsync(ct)).AppName
            : (await tenants.FindByIdAsync(tenant.RequiredTenantId, ct))?.Name
                ?? throw new InvalidOperationException("The organization of the waiting notice is missing.");
        var options = new OutboxEnqueueOptions(DiscardAfterUtc: discardAfterUtc);
        var dispatchPolicy = WhatsAppWaitingDeliveryPolicy.KeyOf(platform ? null : team.Inbox);
        var enqueued = 0;
        foreach (var userId in recipients)
        {
            if (await users.GetByIdAsync(userId, ct) is not { Status: UserStatus.Active, PrimaryEmail: { } email } account) continue;
            var message = await renderer.RenderAsync(new WhatsAppWaitingNotice(email.Value, account.DisplayName, team.Name, waiting,
                oldestWaiting, place, url, platform, account.Culture, account.TimeZoneId), ct);
            outbox.Enqueue(OutboxChannel.Email, JsonSerializer.Serialize(message with { DispatchPolicy = dispatchPolicy }), userId, options);
            enqueued++;
        }
        return enqueued;
    }
}
