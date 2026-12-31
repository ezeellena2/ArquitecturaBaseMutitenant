using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Decide el destino bajo el bloqueo del chat, antes de copiar texto, vista previa o fotos a Consultas.
/// La elección explícita y los botones privados nunca se degradan a un mensaje ordinario.
/// </summary>
internal sealed class PlatformWhatsAppServiceRequestWriter(IEnumerable<IServiceRequestIntake> intakes)
{
    private readonly IServiceRequestIntake? _intake = intakes.SingleOrDefault();

    internal bool IsAvailable => _intake?.IsAvailable == true;

    internal async Task<bool> ClaimAsync(WhatsAppInboundContext context, PlatformWhatsAppChat chat,
        WhatsAppBotOption? selected, DateTime nowUtc, CancellationToken ct)
    {
        var message = context.Message;
        var reply = message.ReplyId;
        if (reply is BotButtons.SignIn or BotButtons.Recover || BotButtons.ParseOption(reply) == PlatformWhatsAppBot.SignInOptionId
            || selected is { Action: WhatsAppBotAction.Team or WhatsAppBotAction.Reply }) return false;

        var start = selected?.Action == WhatsAppBotAction.Support;
        var choice = BotButtons.IsServiceChoice(reply);
        if (_intake is null) return start || choice;

        var sender = context.AuthoringSender;
        var advance = IsAvailable && !chat.IsAttended && CanAdvance(context, sender, nowUtc);
        var input = new ServiceRequestInput(message.Id, chat.ChannelId, chat.Id, message.OccurredAtUtc,
            sender?.UserId, sender is null ? null : message.OriginalMethodId, sender?.VerifiedAtUtc,
            start && advance, advance, choice ? reply : null, advance ? message.EncryptedText : null,
            message.ContentType, advance ? message.MediaId : null, advance ? message.MediaMimeType : null,
            advance ? message.MediaSha256 : null);
        return await _intake.TryAcceptAsync(input, ct) || start || choice;
    }

    private static bool CanAdvance(WhatsAppInboundContext context, WhatsAppAuthoringSender? sender, DateTime nowUtc)
    {
        var message = context.Message;
        return sender is not null && message.OriginalMethodId is not null
            && context.Channel is { Status: WhatsAppNumberStatus.Connected } channel
            && channel.Id == message.ChannelId && channel.PhoneNumberId == message.PhoneNumberId
            && sender.VerifiedAtUtc <= message.OccurredAtUtc && message.OccurredAtUtc <= nowUtc
            && message.OccurredAtUtc + WhatsAppChatBase.Window > nowUtc;
    }
}
