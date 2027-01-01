using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Entrega una sola respuesta por el transporte con recibo, fuera de la transacción de entrada.</summary>
internal sealed class WhatsAppServiceRequestSender(IWhatsAppServiceRequestReader routes,
    IEnumerable<IServiceRequestReplySource> sources,
    [FromKeyedServices(ServiceRequestReplyKey.Channel)] IChannelReceiptSender transport, TimeProvider clock) : IChannelReceiptSender
{
    public string Key => ServiceRequestReplyKey.Channel;

    public Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken) =>
        Task.FromResult(Reject());

    public Task SendAsync(string payload, CancellationToken cancellationToken) =>
        throw Invariant.Broken("A service reply must be dispatched with its outbox identifier and receipt.");

    public async Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, Guid? organizationId, Guid messageId, Guid leaseId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (organizationId is not null || messageId == Guid.Empty || transport.Key != "whatsapp"
            || sources.SingleOrDefault() is not { } source || string.IsNullOrWhiteSpace(payload)) return Reject();
        ServiceRequestReplyKey? key;
        try { key = JsonSerializer.Deserialize<ServiceRequestReplyKey>(payload); }
        catch (JsonException) { return Reject(); }
        if (key is null || key.ChatId == Guid.Empty || key.MessageId == Guid.Empty) return Reject();

        var route = await routes.ReadAsync(key, messageId, cancellationToken);
        if (route is null || route.LeaseId != leaseId || route.Key != key || route.OutboxId != messageId || !IsCurrent(route)) return Reject();
        var reply = await source.PrepareAsync(key, route.Contact, route.Language, cancellationToken);
        if (reply is null || reply.Key != key || reply.Contact != route.Contact) return Reject();
        if (!await source.IsCurrentAsync(reply, cancellationToken)
            || await routes.ReadAsync(key, messageId, cancellationToken) != route) return Reject();

        cancellationToken.ThrowIfCancellationRequested();
        if (!IsCurrent(route) || Build(route, reply) is not { } message) return Reject();
        message.Validate();
        return await transport.SendWithReceiptAsync(JsonSerializer.Serialize(message), null, messageId, cancellationToken);
    }

    private bool IsCurrent(WhatsAppServiceRequestRouteRow route)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        return route.Contact.ChannelId != Guid.Empty && route.Language is "es" or "en"
            && !string.IsNullOrWhiteSpace(route.PhoneNumberId) && route.PhoneNumberId.Length <= TextLimits.ShortName
            && PhoneNumber.Create(route.Phone).IsSuccess
            && route.OccurredAtUtc.Kind == DateTimeKind.Utc && route.OccurredAtUtc <= now
            && route.OccurredAtUtc > now - WhatsAppChatBase.Window
            && route.LeaseId != Guid.Empty && route.LeaseExpiresAtUtc.Kind == DateTimeKind.Utc && route.LeaseExpiresAtUtc > now
            && route.DeadlineUtc.Kind == DateTimeKind.Utc && route.DeadlineUtc > now;
    }

    private WhatsAppOutboundMessage? Build(WhatsAppServiceRequestRouteRow route, ServiceRequestReply reply)
    {
        var end = route.OccurredAtUtc + WhatsAppChatBase.Window;
        if (route.DeadlineUtc < end) end = route.DeadlineUtc;
        if (reply.ExpiresAtUtc is { } expires)
        {
            if (expires.Kind != DateTimeKind.Utc) return null;
            if (expires < end) end = expires;
        }
        else if (route.Contact.UserId is not null || reply.Options.Count != 0) return null;
        if (end <= clock.GetUtcNow().UtcDateTime
            || string.IsNullOrWhiteSpace(reply.Text) || reply.Text.Length > WhatsAppTextLimits.MessageText) return null;

        if (reply.Options.Count > WhatsAppFeature.MaxMenuOptions) return null;
        var rows = reply.Options.Select(item => new WhatsAppReplyButton(item.Key, item.Value)).ToArray();
        if (rows.Length > 0 && reply.Text.Length > WhatsAppTextLimits.BotText
            || rows.Select(row => row.Title?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() != rows.Length
            || rows.Any(row => !BotButtons.IsServiceChoice(row.Id) || string.IsNullOrWhiteSpace(row.Title)
                || row.Title.Length > WhatsAppOutboundMessage.MaxListRowTitle)) return null;
        return new(route.PhoneNumberId, route.Phone, string.Empty, route.Language, [], Body: reply.Text, ReplyExpiresAtUtc: end,
            ChannelId: route.Contact.ChannelId, ListButton: rows.Length == 0 ? null : WhatsAppTexts.Get("Bot.MenuButton", route.Language),
            ListRows: rows.Length == 0 ? null : rows);
    }

    private static OutboxDeliveryReceipt Reject() => OutboxDeliveryReceipt.Rejected("ServiceRequest.Unavailable", retryable: false);
}
