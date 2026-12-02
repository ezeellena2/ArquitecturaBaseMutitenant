using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// El número que manda una difusión: el primero conectado de la organización cuya cuenta de WhatsApp tiene la plantilla
/// aprobada. Si solo la tienen números bloqueados, devuelve el motivo y el canal con precedencia
/// <c>ReconnectRequired &gt; Restricted &gt; PaymentMissing</c>.
/// </summary>
internal sealed class WhatsAppBroadcastChannelResolver(IWhatsAppChannelReader channels, IWhatsAppTemplateReader templates,
    WhatsAppChannelUsageWriter usage, TimeProvider clock)
{
    internal Task<WhatsAppTemplateRow?> FindTemplateAsync(Guid templateId, CancellationToken ct) => templates.FindAsync(false, templateId, ct);

    internal Task<WhatsAppChannel?> MarkReconnectRequiredAsync(string phoneNumberId, CancellationToken ct) =>
        usage.MarkReconnectRequiredAsync(phoneNumberId, ct);

    internal async Task<Result<WhatsAppSendingChannelRow>> ResolveAsync(WhatsAppTemplateRow template, CancellationToken ct)
    {
        var detailed = await ResolveDetailedAsync(template, ct);
        return detailed.Channel is { } channel ? channel : detailed.Error ?? WhatsAppErrors.TemplateNotApproved;
    }

    internal async Task<WhatsAppBroadcastResolution> ResolveDetailedAsync(WhatsAppTemplateRow template, CancellationToken ct)
    {
        if (template.Category != WhatsAppTemplateCategory.Marketing)
            return new(null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        WhatsAppBroadcastResolution? candidate = null;
        var priority = int.MaxValue;
        foreach (var account in await channels.ListTemplateAccountsAsync(platform: false, ct))
        {
            if (!await templates.IsApprovedInAsync(account.WabaId, template.MetaName, template.MetaLanguage, ct)
                || await channels.FindSendingAsync(account.ChannelId, string.Empty, ct) is not { } channel) continue;
            var status = WhatsAppChannel.ResolveStatus(channel.Status, channel.RestrictedUntilUtc, channel.IsPermanentlyRestricted, nowUtc);
            if (status == WhatsAppNumberStatus.Connected)
                return new(channel, null, null, null);
            var (rank, next) = status switch
            {
                WhatsAppNumberStatus.ReconnectRequired => (0, new WhatsAppBroadcastResolution(
                    null, WhatsAppErrors.ConversationReconnectRequired, WhatsAppBroadcastPauseReason.ChannelReconnectRequired, channel.Id)),
                WhatsAppNumberStatus.Restricted => (1, new WhatsAppBroadcastResolution(
                    null,
                    WhatsAppErrors.ConversationNumberRestricted(channel.IsPermanentlyRestricted ? null : channel.RestrictedUntilUtc),
                    WhatsAppBroadcastPauseReason.ChannelRestricted,
                    channel.Id)),
                WhatsAppNumberStatus.PaymentMissing => (2, new WhatsAppBroadcastResolution(
                    null, WhatsAppErrors.ConversationPaymentRequired, WhatsAppBroadcastPauseReason.ChannelPaymentMissing, channel.Id)),
                _ => (3, new WhatsAppBroadcastResolution(
                    null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, channel.Id)),
            };
            if (rank < priority)
            {
                priority = rank;
                candidate = next;
            }
        }
        return candidate ?? new(null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
    }
}

internal readonly record struct WhatsAppBroadcastResolution(
    WhatsAppSendingChannelRow? Channel,
    Error? Error,
    WhatsAppBroadcastPauseReason? PauseReason,
    Guid? BlockerChannelId);
