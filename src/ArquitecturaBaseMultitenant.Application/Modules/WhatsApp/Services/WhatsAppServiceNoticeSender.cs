using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Prepara el último intento del outbox con la ventana actual del número de Plataforma.</summary>
internal sealed class WhatsAppServiceNoticeSender(IWhatsAppServiceNoticeReader routes, TimeProvider clock) : IServiceNoticeSender
{
    private static readonly ResourceManager Texts = new(
        "ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources.ServiceNotice", typeof(WhatsAppServiceNoticeSender).Assembly);

    public async Task<OutboxDeliveryReceipt> SendAsync(ServiceNoticeTarget target, IServiceNoticePreference preference,
        IChannelReceiptSender transport, CancellationToken ct)
    {
        var route = await routes.ReadAsync(target.UserId, ct);
        if (route is null || string.IsNullOrWhiteSpace(route.PhoneNumberId) || transport.Key != "whatsapp")
            return Reject("ServiceNotice.Unavailable");
        if (route.UserId != target.UserId) return Reject("ServiceNotice.Revoked");
        if (route.VerifiedPhone is not { } phone || PhoneNumber.Create(phone).IsFailure)
            return Reject("ServiceNotice.Phone");

        var approved = await preference.AuthorizeAsync(target, ct);
        if (approved is null || approved.Target != target || approved.FactIds.Count == 0)
            return Reject("ServiceNotice.Revoked");
        var current = await routes.ReadAsync(target.UserId, ct);
        if (current != route) return Reject("ServiceNotice.Changed");

        var final = await preference.AuthorizeAsync(target, ct);
        if (final is null || final.Target != target || !approved.FactIds.SequenceEqual(final.FactIds))
            return Reject("ServiceNotice.Revoked");
        var message = Prepare(route, final, clock.GetUtcNow().UtcDateTime);
        if (message is null) return Reject("ServiceNotice.Template");
        ct.ThrowIfCancellationRequested();
        message.Validate();
        return await transport.SendWithReceiptAsync(JsonSerializer.Serialize(message), null, target.MessageId, ct);
    }

    private static WhatsAppOutboundMessage? Prepare(WhatsAppServiceNoticeRoute route, ServiceNotice notice, DateTime nowUtc)
    {
        var language = route.Language;
        if (language is not ("es" or "en")) return null;
        if (route.LastInboundAtUtc is { Kind: DateTimeKind.Utc } inbound && inbound <= nowUtc &&
            inbound + WhatsAppChatBase.Window > nowUtc)
        {
            if (route.PublicOrigin.Scheme != Uri.UriSchemeHttps || !notice.Path.StartsWith('/') ||
                !Uri.TryCreate(route.PublicOrigin, notice.Path, out var link) || link.Authority != route.PublicOrigin.Authority ||
                link.Scheme != Uri.UriSchemeHttps || link.UserInfo.Length > 0) return null;
            var culture = CultureInfo.GetCultureInfo(language);
            return new(route.PhoneNumberId!, route.VerifiedPhone!, string.Empty, language, [],
                Body: Texts.GetString("Body", culture), LinkLabel: Texts.GetString("Link", culture),
                LinkUrl: link.AbsoluteUri, ReplyExpiresAtUtc: inbound + WhatsAppChatBase.Window);
        }
        return route.TemplateAvailable
            ? new(route.PhoneNumberId!, route.VerifiedPhone!, "soporte_novedad", language, [notice.Organization])
            : null;
    }

    private static OutboxDeliveryReceipt Reject(string code) => OutboxDeliveryReceipt.Rejected(code, retryable: false);
}
