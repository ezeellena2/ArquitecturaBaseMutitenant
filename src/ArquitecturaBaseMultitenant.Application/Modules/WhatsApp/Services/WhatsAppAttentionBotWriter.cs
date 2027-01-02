using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El bot de un número de la organización, dentro de la transacción de la entrada (ADR 0038). Una conversación empieza
/// cuando la ventana de 24 horas estaba cerrada: los empleados pasan directo a su equipo, sin menú; los clientes reciben la
/// bienvenida o «Fuera de horario» con el menú. Elegir una opción la pasa a un equipo o contesta su texto, y ahí termina la
/// parte del bot: si «Además» lo pide, pregunta una sola vez por promociones y ofrece una sola vez vincular la cuenta (D2).
/// Lo que dice el bot queda en la conversación, sin autor, y en la copia de la persona si está vinculada. Nunca responde
/// fuera de las 24 horas, desde un número desconectado (D7) ni sin medio de pago pasado el cupo mensual gratis (D1); en ese
/// último caso sigue su recorrido sin mandar nada: el consentimiento, la vinculación y el pase a un equipo quedan igual.
/// </summary>
internal sealed class WhatsAppAttentionBotWriter(IWhatsAppBotRepository bots, WhatsAppBotResolver resolver, IWhatsAppChatRepository chats,
    WhatsAppTeamGuard teamGuard, IWhatsAppChannelRepository channels, ITimeZoneService zones, IOutbox outbox,
    WhatsAppConversationLinkWriter links, TimeProvider clock)
{
    internal async Task RespondAsync(WhatsAppInboundContext context, WhatsAppChat chat, WhatsAppCustomer? customer, bool newConversation,
        DateTime occurredAtUtc, bool isUnsubscribe, CancellationToken ct, bool enablesMenu = true, bool assistantMenu = false)
    {
        if (customer is null)
        {
            if (newConversation && (enablesMenu || !chat.IsAttended) && context.Channel is { } internalChannel &&
                (await ReadBotAsync(internalChannel.Id, ct)).EmployeesTeamId is { } team)
                await RouteAsync(chat, team, ct);
            return;
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await WhatsAppServiceReplyPolicy.BotWindowAsync(context.Channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct)
            is not { } window) return;
        var channel = context.Channel!;
        var replyId = context.Message.ReplyId;
        var bot = await ReadBotAsync(channel.Id, ct);
        var turn = new Turn(channel, chat, await resolver.OrganizationCultureAsync(ct), window, nowUtc);
        if (replyId is BotButtons.PromotionsYes or BotButtons.PromotionsNo)
        {
            var accepted = replyId == BotButtons.PromotionsYes;
            // Con la hora del mensaje, como la baja por texto: si la baja es posterior y llegó antes, ni cambia ni contesta.
            if (customer.AnswerPromotions(accepted, occurredAtUtc, nowUtc))
                await SendAsync(turn, WhatsAppTexts.Get(accepted ? "Bot.PromotionsAccepted" : "Bot.PromotionsDeclined", turn.Profile), ct);
            return;
        }
        // La baja ya la registró la entrada (por botón o palabra clave); el bot la confirma y corta el menú.
        if (isUnsubscribe || replyId == BotButtons.Unsubscribe)
        {
            await SendAsync(turn, WhatsAppTexts.Get("Bot.Unsubscribed", turn.Profile), ct);
            return;
        }
        if (replyId == BotButtons.LinkAccount)
        {
            if (await links.LinkAsync(chat, context, nowUtc, ct)) await SendAsync(turn, WhatsAppTexts.Get("Bot.LinkDone", turn.Profile), ct);
            return;
        }
        // Una persona ya la atiende o la espera un equipo: el bot no se mete.
        if ((!enablesMenu && !assistantMenu) || chat.IsAttended) return;
        if ((!assistantMenu || !newConversation) &&
            BotButtons.ParseOption(replyId) is { } optionId && bot.FindOption(optionId) is { } option)
        {
            if (option.Action == WhatsAppBotAction.Team && option.TeamId is { } teamId)
                await RouteAsync(chat, teamId, ct);
            else await SendAsync(turn, option.Reply!, ct);
            chat.CompleteAssistantTeamMenu();
            await FinishAsync(turn, bot, customer, context, ct);
            return;
        }
        if (!newConversation)
        {
            // Un texto libre, o una opción que ya no está, mientras espera el menú (E24): se le reenvía una vez; al siguiente
            // deja de esperar y lo contesta el asistente principal, porque la entrada encola su turno sin menú pendiente.
            if (assistantMenu && chat.AssistantTeamMenuOutboxId is not null) await RemindAssistantMenuAsync(turn, bot, ct);
            return;
        }
        var body = bot.IsOpenAt(zones.ConvertToLocal(nowUtc, bot.TimeZoneId)) ? bot.Welcome : bot.OutOfHours;
        if (bot.Options.Count > 0)
        {
            var outboxId = await SendAsync(turn, body, ct, rows: [.. WhatsAppBotReplyBuilder.Rows(bot.Options)]);
            if (assistantMenu && outboxId is { } menuId) chat.AwaitAssistantTeamMenu(menuId);
            return;
        }

        if (assistantMenu) return;
        await SendAsync(turn, body, ct);
        await FinishAsync(turn, bot, customer, context, ct);
    }

    private async Task RemindAssistantMenuAsync(Turn turn, WhatsAppBot bot, CancellationToken ct)
    {
        var chat = turn.Chat;
        if (chat.AwaitsAssistantTeamMenuReminder && bot.Options.Count > 0 &&
            await SendAsync(turn, WhatsAppTexts.Get("Bot.AssistantMenuReminder", turn.Profile), ct,
                rows: [.. WhatsAppBotReplyBuilder.Rows(bot.Options)]) is { } reminderId)
            chat.AwaitAssistantTeamMenu(reminderId, reminder: true);
        else chat.CompleteAssistantTeamMenu();
    }

    private async Task<WhatsAppBot> ReadBotAsync(Guid channelId, CancellationToken ct) =>
        await bots.GetAsync(channelId, null, ct) ?? await resolver.OrganizationAsync(channelId, ct);

    private async Task RouteAsync(WhatsAppChat chat, Guid teamId, CancellationToken ct)
    {
        await teamGuard.LockAsync(chat.Inbox, teamId, ct);
        if (await teamGuard.ExistsInScopeAsync(chat.Inbox, teamId, ct)) chat.RouteToTeam(teamId);
    }

    /// <summary>
    /// Terminada la parte del bot, «Además»: promociones, una sola vez por contacto, y vincular la cuenta, una vez por titular
    /// del número (KAN-13). Lo que no se pudo mandar (sin medio de pago y sin cupo) no se marca como preguntado ni ofrecido: va
    /// la próxima vez.
    /// </summary>
    private async Task FinishAsync(Turn turn, WhatsAppBot bot, WhatsAppCustomer customer, WhatsAppInboundContext context, CancellationToken ct)
    {
        if (!turn.Window.CanSend) return;
        if (bot.AskPromotions && customer.Consent == WhatsAppConsent.NoAnswer && customer.PromotionsAskedAtUtc is null)
        {
            await SendAsync(turn, WhatsAppTexts.Get("Bot.PromotionsQuestion", turn.Profile), ct, buttons:
                [new(BotButtons.PromotionsYes, WhatsAppTexts.Get("Bot.PromotionsYes", turn.Profile)),
                    new(BotButtons.PromotionsNo, WhatsAppTexts.Get("Bot.PromotionsNo", turn.Profile))]);
            customer.MarkPromotionsAsked(turn.NowUtc);
        }
        if (bot.OfferAccountLink && customer.LinkOfferPendingFor(context.OriginalMethodVerifiedAtUtc)
            && await links.CanLinkAsync(turn.Chat, context, ct))
        {
            await SendAsync(turn, WhatsAppTexts.Get("Bot.LinkOffer", turn.Profile), ct,
                buttons: [new(BotButtons.LinkAccount, WhatsAppTexts.Get("Bot.LinkButton", turn.Profile))]);
            customer.MarkLinkOffered(turn.NowUtc);
        }
    }

    /// <summary>Lo que dice el bot: a la cola, a la conversación y a la copia vinculada. Sin poder mandar, nada de eso.</summary>
    private async Task<Guid?> SendAsync(Turn turn, string body, CancellationToken ct, IReadOnlyList<WhatsAppReplyButton>? rows = null,
        IReadOnlyList<WhatsAppReplyButton>? buttons = null)
    {
        if (!turn.Window.CanSend) return null;
        var message = WhatsAppBotReplyBuilder.Attention(turn.Channel, turn.Chat.WaId, body, turn.Window.ExpiresAtUtc, turn.Profile,
            rows, buttons);
        var discardAfterUtc = await resolver.ReplyDeadlineUtcAsync(turn.NowUtc, turn.Window.ExpiresAtUtc, ct);
        var outboxId = outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message), options: message.QueueOptions(OutboxPriority.Reply, discardAfterUtc));
        chats.Add(WhatsAppChatMessage.Outbound(turn.Chat.Id, WhatsAppChatMessageKind.Text, null, null, body, outboxId, null, turn.NowUtc));
        turn.Chat.RecordBotReply(turn.NowUtc, body);
        turn.Chat.TrackAutomaticReply(outboxId);
        await links.CopyAsync(turn.Chat.Id, WhatsAppMessageDirection.Outbound, body, null, turn.NowUtc, null, ct);
        return outboxId;
    }

    private sealed record Turn(WhatsAppInboundChannel Channel, WhatsAppChat Chat, CultureProfile Profile, WhatsAppBotReplyWindow Window,
        DateTime NowUtc);
}
