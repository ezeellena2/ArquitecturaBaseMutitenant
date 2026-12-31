using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Una cita del aviso no entra a la bandeja, el bot ni el pedido, aun si ya perdió acceso.</summary>
internal sealed class WhatsAppServiceNoticeReplyIssuer(IOutbox outbox, IOutboxValidityPolicy validity, TimeProvider clock)
    : IWhatsAppInboundConsumer
{
    public async Task ConsumeAsync(WhatsAppInboundContext context, CancellationToken ct)
    {
        var message = context.Message;
        if (context.Channel is not { OrganizationId: null } channel || message.Direction != WhatsAppMessageDirection.Inbound ||
            !WhatsAppServiceNoticeReply.TryRead(message.ReplyId, out var id)) return;
        context.ServiceNoticeHandled = true;
        message.ClearPersonalData();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var end = message.OccurredAtUtc + WhatsAppChatBase.Window;
        if (context.AuthoringSender is not { } sender || message.OriginalMethodId is not { } method ||
            context.Contact is not { } contact || channel.Status != WhatsAppNumberStatus.Connected ||
            message.ChannelId != channel.Id || message.PhoneNumberId != channel.PhoneNumberId ||
            message.OccurredAtUtc < sender.VerifiedAtUtc || message.OccurredAtUtc > nowUtc || end <= nowUtc) return;
        var deadline = await validity.ResolveDeadlineUtcAsync(OutboxValidityCategory.BotAutoReply, nowUtc, ct, capAtUtc: end);
        var reply = new WhatsAppServiceNoticeReply(id, sender.UserId, method, channel.Id);
        outbox.Enqueue(WhatsAppServiceNoticeReply.ReplyChannel, JsonSerializer.Serialize(reply), sender.UserId,
            new OutboxEnqueueOptions(channel.PhoneNumberId + "|" + contact.WaId, OutboxPriority.Reply, deadline)
            { SuppressAmbientTenant = true });
    }
}
