using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Dentro de la entrada, decide el modo efectivo antes de agregar el mensaje y conserva sus transiciones.</summary>
internal sealed class WhatsAppAttentionWriter(IWhatsAppAttentionRepository settings, IWhatsAppChatRepository chats,
    WhatsAppModulePolicy modules, WhatsAppAttentionBotWriter bot, WhatsAppAssistantTurnIssuer assistantTurns,
    WhatsAppAssistantButtonWriter assistantButtons)
{
    internal async Task<bool> ApplyInboundAsync(WhatsAppChat chat, bool created, bool startsWithBot,
        DateTime occurredAtUtc, CancellationToken ct)
    {
        var enabled = await modules.IsAssistantCurrentEnabledAsync(ct);
        var policy = enabled ? await settings.FindAsync(chat.Inbox, ct) : null;
        if (created && policy is not null) chat.SetInitialAttention(policy.Mode);
        else if (chat.ReturnAttention(policy, occurredAtUtc) is { } change) chats.Add(change);
        chat.ObserveAttentionInbound(occurredAtUtc);

        // Conserva la reapertura previa para una organización sin configuración de atención.
        if (!created && startsWithBot && policy is null && !chat.Pinned && chat.AttentionMode == WhatsAppAttentionMode.Person)
            chat.RestartWithBot();

        return !enabled || chat.AttentionMode == WhatsAppAttentionMode.Person;
    }

    internal Task RespondAsync(WhatsAppInboundContext context, WhatsAppChat chat, WhatsAppCustomer? customer,
        bool startsWithBot, DateTime occurredAtUtc, bool unsubscribe, bool enablesMenu, CancellationToken ct) =>
        bot.RespondAsync(context, chat, customer, startsWithBot, occurredAtUtc, unsubscribe, ct, enablesMenu);

    internal async Task ScheduleAssistantAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage received,
        string? replyId, DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppOptOutPolicy.IsOptOut(received.Text, replyId) &&
            await assistantButtons.ShouldScheduleAsync(chat, received.Id, replyId, nowUtc, ct))
            await assistantTurns.ScheduleAsync(organizationId, chat, received, nowUtc, ct);
    }
}
