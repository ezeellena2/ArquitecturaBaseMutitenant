using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Dentro de la entrada, decide el modo efectivo antes de agregar el mensaje y conserva sus transiciones.</summary>
internal sealed class WhatsAppAttentionWriter(IWhatsAppAttentionRepository settings, IWhatsAppChatRepository chats,
    WhatsAppModulePolicy modules, WhatsAppAttentionBotWriter bot, WhatsAppAssistantTurnIssuer assistantTurns,
    WhatsAppAssistantButtonWriter assistantButtons, WhatsAppAssistantMenuGuard menu, WhatsAppDocumentChoiceWriter documents)
{
    internal async Task<bool> ApplyInboundAsync(WhatsAppChat chat, bool created, bool startsWithBot,
        DateTime occurredAtUtc, CancellationToken ct)
    {
        var enabled = await modules.IsAssistantCurrentEnabledAsync(ct);
        var policy = enabled ? await settings.FindAsync(chat.Inbox, ct) : null;
        if (created && policy is not null) chat.SetInitialAttention(policy.Mode);
        else if (chat.ReturnAttention(policy, occurredAtUtc) is { } change) chats.Add(change);
        chat.ObserveAttentionInbound(occurredAtUtc);

        // Una nueva conversación automática vuelve al bot, salvo que la continúe quien ya la sigue.
        // Conserva también la reapertura previa si la organización no configuró la atención.
        if (!created && startsWithBot && !chat.Pinned && (policy is null || chat.AttentionMode == WhatsAppAttentionMode.Assistant))
            chat.RestartWithBot();

        var manual = !enabled || chat.AttentionMode == WhatsAppAttentionMode.Person;
        if (manual) chat.CompleteAssistantTeamMenu();
        return manual;
    }

    internal async Task RespondAsync(WhatsAppInboundContext context, WhatsAppChat chat, WhatsAppCustomer? customer,
        bool startsWithBot, DateTime occurredAtUtc, bool unsubscribe, bool enablesMenu, CancellationToken ct)
    {
        var assistantMenu = !enablesMenu && await menu.CanRouteAsync(chat, startsWithBot, occurredAtUtc, ct,
            BotButtons.ParseOption(context.Message.ReplyId) is not null);
        await bot.RespondAsync(context, chat, customer, startsWithBot, occurredAtUtc, unsubscribe, ct, enablesMenu, assistantMenu);
    }

    internal Task<bool> TryPersonButtonAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage tap, WhatsAppAuthoringButtonContext button,
        DateTime nowUtc, CancellationToken ct) => assistantButtons.TryPersonAsync(organizationId, chat, tap, button, nowUtc, ct);

    internal Task<bool> TryAuthoringButtonAsync(WhatsAppChat chat, WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct) =>
        assistantButtons.TryAuthoringAsync(chat, button, nowUtc, ct);

    internal async Task<bool> TryDocumentChoiceAsync(WhatsAppChat chat, WhatsAppInboundChannel channel, WhatsAppAuthoringButtonContext button,
        DateTime nowUtc, CancellationToken ct) =>
        !await assistantButtons.IsPersonChoiceAsync(chat, button, ct) &&
        (await assistantButtons.TryMenuAsync(chat, channel, button, nowUtc, ct) ||
        await documents.TryApplyAsync(chat, channel, button.ReplyId, button.WasAssistant, nowUtc, ct));

    internal async Task ScheduleAssistantAsync(Guid organizationId, WhatsAppChat chat, WhatsAppChatMessage received,
        WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct)
    {
        if (chat.AssistantTeamMenuOutboxId is null && !WhatsAppOptOutPolicy.IsOptOut(received.Text, button.ReplyId) &&
            await assistantButtons.ShouldScheduleAsync(chat, received.Id, button, nowUtc, ct))
            await assistantTurns.ScheduleAsync(organizationId, chat, received, nowUtc, ct);
    }
}
