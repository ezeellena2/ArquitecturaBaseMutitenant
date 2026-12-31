using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Domain.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El bot del número de Plataforma con las consultas prendidas (ADR 0038, precisión del 03/10), sin «Además». El menú
/// empieza por «Entrar a mi cuenta», que manda la respuesta de ingreso de la Etapa 8 con sus ramas (ADR 0049): el botón
/// que abre el ingreso, sin enlace secreto (179). Esa respuesta sale como el bot de ingreso, sin quedar en la conversación.
/// </summary>
internal sealed class PlatformWhatsAppBotWriter(IPlatformWhatsAppBotRepository bots, WhatsAppBotResolver resolver,
    PlatformWhatsAppServiceRequestWriter requests,
    IPlatformWhatsAppChatRepository chats, WhatsAppTeamGuard teamGuard, IWhatsAppChannelRepository channels,
    WhatsAppSignInReplyIssuer signIn, ITimeZoneService zones, IOutbox outbox, TimeProvider clock)
{
    internal async Task<WhatsAppBotOption?> SelectedAsync(string? replyId, CancellationToken ct) =>
        BotButtons.ParseOption(replyId) is { } id && id != PlatformWhatsAppBot.SignInOptionId
            ? (await bots.GetAsync(null, ct) ?? await resolver.PlatformAsync(ct)).FindOption(id) : null;

    internal async Task RespondAsync(WhatsAppInboundContext context, PlatformWhatsAppChat chat, bool newConversation,
        WhatsAppBotOption? selected, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // Desconectado o con la ventana cerrada no hace nada; sin medio de pago y sin cupo, sigue sin mandar (D1).
        if (await WhatsAppServiceReplyPolicy.BotWindowAsync(context.Channel, chat.WindowOpenUntilUtc, nowUtc, channels, zones, ct)
            is not { } window) return;
        var channel = context.Channel!;
        var replyId = context.Message.ReplyId;
        var optionId = BotButtons.ParseOption(replyId);
        if (optionId == PlatformWhatsAppBot.SignInOptionId || replyId is BotButtons.SignIn or BotButtons.Recover)
        {
            if (window.CanSend) await signIn.IssueAsync(context, chat.WaId, window.ExpiresAtUtc, consultations: true, ct);
            return;
        }
        if (chat.IsAttended || selected is null && !newConversation) return;
        var profile = await resolver.CultureAsync(context.OriginalAccount?.Culture, ct);
        if (selected is { } option)
        {
            if (option.Action == WhatsAppBotAction.Team && option.TeamId is { } teamId)
            {
                if (await teamGuard.LockAndExistsAsync(platform: true, teamId, ct))
                    chat.RouteToTeam(teamId);
            }
            else if (option.Action == WhatsAppBotAction.Reply)
                await SendAsync(channel, chat, option.Reply!, window, profile, nowUtc, ct);
            return;
        }
        var bot = await bots.GetAsync(null, ct) ?? await resolver.PlatformAsync(ct);
        var options = bot.Options.Where(option => option.Action != WhatsAppBotAction.Support || requests.IsAvailable);
        var body = bot.IsOpenAt(zones.ConvertToLocal(nowUtc, bot.TimeZoneId)) ? bot.Welcome : bot.OutOfHours;
        await SendAsync(channel, chat, body, window, profile, nowUtc, ct,
            [new(BotButtons.Option(PlatformWhatsAppBot.SignInOptionId), WhatsAppTexts.Get("Bot.SignInOption", profile)),
                .. WhatsAppBotReplyBuilder.Rows(options)]);
    }

    /// <summary>Lo que dice el bot: a la cola y a la conversación. Sin poder mandar, nada de eso.</summary>
    private async Task SendAsync(WhatsAppInboundChannel channel, PlatformWhatsAppChat chat, string body, WhatsAppBotReplyWindow window,
        Common.Formatting.CultureProfile profile, DateTime nowUtc, CancellationToken ct, IReadOnlyList<WhatsAppReplyButton>? rows = null)
    {
        if (!window.CanSend) return;
        var message = WhatsAppBotReplyBuilder.Attention(channel, chat.WaId, body, window.ExpiresAtUtc, profile, rows);
        var discardAfterUtc = await resolver.ReplyDeadlineUtcAsync(nowUtc, window.ExpiresAtUtc, ct);
        var outboxId = outbox.Enqueue("whatsapp", JsonSerializer.Serialize(message), options: message.QueueOptions(OutboxPriority.Reply, discardAfterUtc));
        chats.Add(PlatformWhatsAppChatMessage.Outbound(chat.Id, WhatsAppChatMessageKind.Text, null, null, body, outboxId, null, nowUtc));
        chat.RecordBotReply(nowUtc, body);
    }
}
