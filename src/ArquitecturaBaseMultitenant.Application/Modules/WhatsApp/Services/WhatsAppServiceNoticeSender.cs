using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Prepara el último intento del outbox con la ventana actual del número de Plataforma.</summary>
internal sealed class WhatsAppServiceNoticeSender(IWhatsAppServiceNoticeReader routes, TimeProvider clock) : IServiceNoticeSender
{
    public async Task<OutboxDeliveryReceipt> SendAsync(ServiceNoticeTarget target, IServiceNoticePreference preference,
        IChannelReceiptSender transport, CancellationToken ct)
    {
        var route = await routes.ReadAsync(target.UserId, ct);
        if (route is null || string.IsNullOrWhiteSpace(route.PhoneNumberId) || transport.Key != "whatsapp")
            return Reject("ServiceNotice.Unavailable");
        if (route.UserId != target.UserId) return Reject("ServiceNotice.Revoked");
        if (route.VerifiedPhoneMethodId is not { } methodId || methodId == Guid.Empty ||
            route.VerifiedPhone is not { } phone || PhoneNumber.Create(phone).IsFailure)
            return Reject("ServiceNotice.Phone");

        var recipient = new ServiceNoticeRecipient(target.UserId, methodId);
        var approved = await preference.AuthorizeAsync(target, methodId, ct);
        if (approved is null || approved.Target != target || approved.VerifiedRecipient != recipient || approved.FactIds.Count == 0)
            return Reject("ServiceNotice.Revoked");
        var current = await routes.ReadAsync(target.UserId, ct);
        if (current != route) return Reject("ServiceNotice.Changed");

        var final = await preference.AuthorizeAsync(target, methodId, ct);
        if (final is null || final.Target != target || final.VerifiedRecipient != recipient ||
            !approved.FactIds.SequenceEqual(final.FactIds))
            return Reject("ServiceNotice.Revoked");
        var message = Prepare(route, final, clock.GetUtcNow().UtcDateTime);
        if (message is null) return Reject("ServiceNotice.Template");
        ct.ThrowIfCancellationRequested();
        message.Validate();
        return await transport.SendWithReceiptAsync(JsonSerializer.Serialize(message), null, target.MessageId, ct);
    }

    private static WhatsAppOutboundMessage? Prepare(WhatsAppServiceNoticeRouteRow route, ServiceNotice notice, DateTime nowUtc)
    {
        var language = route.Language;
        if (language is not ("es" or "en")) return null;
        if (route.WindowEnd(nowUtc) is { } end)
        {
            if (WhatsAppServiceNoticeRouteRow.Link(route.PublicOrigin, notice.Path) is not { } link) return null;
            var culture = CultureInfo.GetCultureInfo(language);
            return new(route.PhoneNumberId!, route.VerifiedPhone!, string.Empty, language, [],
                Body: WhatsAppTexts.ResourceManager.GetString("ServiceNotice.Body", culture), LinkLabel: WhatsAppTexts.ResourceManager.GetString("ServiceNotice.Link", culture),
                LinkUrl: link, ReplyExpiresAtUtc: end, ChannelId: route.ChannelId);
        }
        return route.TemplateAvailable
            ? new(route.PhoneNumberId!, route.VerifiedPhone!, route.TemplateName, language, [notice.Organization], ChannelId: route.ChannelId)
            : null;
    }

    private static OutboxDeliveryReceipt Reject(string code) => OutboxDeliveryReceipt.Rejected(code, retryable: false);
}
