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
        if (BelongsToMenu(reply, selected)) return false;

        var start = selected?.Action == WhatsAppBotAction.Support;
        var choice = BotButtons.IsServiceChoice(reply);
        if (_intake is null) return start || choice;

        var sender = context.AuthoringSender;
        var active = IsAvailable && !chat.IsAttended && IsCurrent(context, nowUtc, start, choice);
        var advance = active && sender is not null && message.OriginalMethodId is not null
            && sender.VerifiedAtUtc <= message.OccurredAtUtc;
        var type = message.Kind == WhatsAppMessageKind.Text ? "text" : message.ContentType;
        var input = new ServiceRequestInput(message.Id, chat.ChannelId, chat.Id, message.OccurredAtUtc,
            sender?.UserId, sender is null ? null : message.OriginalMethodId, sender?.VerifiedAtUtc,
            start && active && (advance || sender is null), advance, choice ? reply : null, advance ? message.EncryptedText : null,
            type, advance ? message.MediaId : null, advance ? message.MediaMimeType : null,
            advance ? message.MediaSha256 : null);
        return await _intake.TryAcceptAsync(input, ct) || start || choice;
    }

    private static bool BelongsToMenu(string? reply, WhatsAppBotOption? selected) =>
        reply is BotButtons.SignIn or BotButtons.Recover || BotButtons.ParseOption(reply) == PlatformWhatsAppBot.SignInOptionId
        || selected is { Action: WhatsAppBotAction.Team or WhatsAppBotAction.Reply };

    private static bool IsCurrent(WhatsAppInboundContext context, DateTime nowUtc, bool start, bool choice)
    {
        var message = context.Message;
        return (message.ReplyId is null || start || choice)
            && context.Channel is { Status: WhatsAppNumberStatus.Connected, OrganizationId: null, ConsultationsEnabled: true } channel
            && channel.Id == message.ChannelId && channel.PhoneNumberId == message.PhoneNumberId
            && message.OccurredAtUtc <= nowUtc && message.OccurredAtUtc + WhatsAppChatBase.Window > nowUtc;
    }
}
