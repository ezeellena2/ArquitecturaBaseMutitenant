using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Condiciones comunes para responder dentro de la ventana de 24 horas (una persona desde la bandeja, los bots de atención de
/// una organización y de Plataforma, y el bot de ingreso con las consultas apagadas, KAN-187): el número no está desconectado
/// (D7), la ventana sigue abierta y, sin medio de pago, no se alcanzaron los 1.000 mensajes de servicio gratis del mes en la
/// zona horaria del número (D1).
/// </summary>
internal static class WhatsAppServiceReplyPolicy
{
    internal static Task<Result<DateTime>> VerifyAsync(WhatsAppChannel? channel, DateTime? windowOpenUntilUtc, DateTime nowUtc,
        IWhatsAppChannelRepository channels, ITimeZoneService zones, CancellationToken ct) =>
        channel is null
            ? Task.FromResult(Result.Failure<DateTime>(WhatsAppErrors.ConversationReadOnly))
            : VerifyCoreAsync(channel.Id, channel.Status, channel.UsageTimeZoneId, windowOpenUntilUtc, nowUtc, channels, zones, ct);

    internal static Task<Result<DateTime>> VerifyAsync(WhatsAppInboundChannel? channel, DateTime? windowOpenUntilUtc, DateTime nowUtc,
        IWhatsAppChannelRepository channels, ITimeZoneService zones, CancellationToken ct) =>
        channel is null
            ? Task.FromResult(Result.Failure<DateTime>(WhatsAppErrors.ConversationReadOnly))
            : VerifyCoreAsync(channel.Id, channel.Status, channel.UsageTimeZoneId, windowOpenUntilUtc, nowUtc, channels, zones, ct);

    /// <summary>
    /// Para los bots: null con el número desconectado o la ventana cerrada, y entonces el bot no hace nada. Sin medio de pago y
    /// pasado el cupo gratis del mes, la ventana sin poder mandar: el bot sigue su recorrido (el consentimiento, la vinculación,
    /// el pase a un equipo) y no manda nada.
    /// </summary>
    internal static async Task<WhatsAppBotReplyWindow?> BotWindowAsync(WhatsAppInboundChannel? channel, DateTime? windowOpenUntilUtc,
        DateTime nowUtc, IWhatsAppChannelRepository channels, ITimeZoneService zones, CancellationToken ct)
    {
        var allowed = await VerifyAsync(channel, windowOpenUntilUtc, nowUtc, channels, zones, ct);
        if (allowed.IsSuccess) return new WhatsAppBotReplyWindow(allowed.Value, CanSend: true);
        return allowed.Error.Code is WhatsAppErrors.ConversationPaymentRequiredCode or WhatsAppErrors.ConversationReconnectRequiredCode
            && windowOpenUntilUtc is { } expiresAtUtc
            ? new WhatsAppBotReplyWindow(expiresAtUtc, CanSend: false)
            : null;
    }

    private static async Task<Result<DateTime>> VerifyCoreAsync(Guid channelId, WhatsAppNumberStatus status, string usageTimeZoneId,
        DateTime? windowOpenUntilUtc, DateTime nowUtc, IWhatsAppChannelRepository channels, ITimeZoneService zones, CancellationToken ct)
    {
        if (status == WhatsAppNumberStatus.Disconnected) return WhatsAppErrors.ConversationReadOnly;
        if (windowOpenUntilUtc is not { } expiresAtUtc || expiresAtUtc <= nowUtc) return WhatsAppErrors.ConversationWindowClosed;
        if (status == WhatsAppNumberStatus.ReconnectRequired) return WhatsAppErrors.ConversationReconnectRequired;
        if (status == WhatsAppNumberStatus.PaymentMissing)
        {
            var month = WhatsAppChannel.UsageMonth(zones.ConvertToLocal(nowUtc, usageTimeZoneId));
            if ((await channels.GetUsageAsync(channelId, month, ct))?.ServiceDelivered >= WhatsAppFeature.FreeServiceMessagesPerMonth)
                return WhatsAppErrors.ConversationPaymentRequired;
        }
        return expiresAtUtc;
    }
}

/// <summary>Hasta cuándo vale la respuesta del bot y si puede mandarla (sin medio de pago y sin cupo, no).</summary>
internal readonly record struct WhatsAppBotReplyWindow(DateTime ExpiresAtUtc, bool CanSend);
