using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
/// <summary>
/// El bot de ingreso de la Etapa 8 en el número de Plataforma, en la UoW preparada por T06: con las consultas apagadas,
/// cualquier mensaje recibe la respuesta de ingreso, sin enlace secreto (179). Con las consultas prendidas lo reemplaza el
/// bot de atención, que manda esta misma respuesta desde la opción del sistema «Entrar a mi cuenta». Como los bots de
/// atención, no responde desde un número desconectado ni, sin medio de pago, pasado el cupo gratis del mes (D1, KAN-187).
/// </summary>
internal sealed class WhatsAppBotWriter(IWhatsAppChannelSettings settings, WhatsAppSignInReplyIssuer signIn,
    IWhatsAppChannelRepository channels, ITimeZoneService zones, TimeProvider clock) : IWhatsAppInboundConsumer
{
    public async Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
    {
        // Los números de las organizaciones los atiende su propio escritor; las consultas, el de Plataforma.
        if (context.Channel is { OrganizationId: not null } or { ConsultationsEnabled: true }) return;
        if (await settings.GetSnapshotAsync(ct) is not { IsAttending: true, PhoneNumberId: not null }
            || context.Contact is not { } contact
            || context.Message.Kind is not (WhatsAppMessageKind.Text or WhatsAppMessageKind.Interactive)
            || context.Message.Direction != WhatsAppMessageDirection.Inbound) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var expiresAtUtc = contact.LastInboundAtUtc?.AddHours(24);
        if (expiresAtUtc is null || nowUtc >= expiresAtUtc) return;
        // La entrada sin un número conocido (Channel null) responde como siempre: sin número no hay cupo que mirar.
        if (context.Channel is { } channel
            && await WhatsAppServiceReplyPolicy.BotWindowAsync(channel, expiresAtUtc, nowUtc, channels, zones, ct) is not { CanSend: true })
            return;
        await signIn.IssueAsync(context, contact.WaId, expiresAtUtc.Value, consultations: false, ct);
    }
}
