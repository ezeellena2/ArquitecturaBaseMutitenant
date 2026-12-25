using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// La regla única de por qué número sale una difusión (KAN-88): la crea, la manda, la pausa, saca su cola y dice si se puede
/// reanudar, siempre con <see cref="Decide"/>. La plantilla tiene que ser Marketing y estar aprobada (en todas las cuentas de
/// los números vigentes de la organización, como al crearla), y sale por el primer número conectado; si ninguno lo está, el
/// bloqueo con precedencia <c>ReconnectRequired &gt; Restricted &gt; PaymentMissing</c> pausa la difusión, y sin ningún número
/// vigente, o mientras Meta revisa la plantilla en la cuenta de alguno, la pausa <c>ChannelUnavailable</c>. Si Meta la rechazó, la
/// pausó o la dio de baja no hay pausa: sus destinatarios no salen. Tampoco salen, ni hay pausa, si la plantilla se creó sin
/// «No recibir más» (KAN-45): una Utility que Meta pasó a Marketing no tiene el botón y no sirve para difusiones, ni al crearlas
/// ni al mandarlas; en una conversación sí.
/// </summary>
internal sealed class WhatsAppBroadcastChannelResolver(IWhatsAppBroadcastReader broadcasts, IWhatsAppTemplateReader templates,
    IOutboxValidityPolicy validity, TimeProvider clock)
{
    internal ValueTask<TimeSpan> BroadcastValidityAsync(CancellationToken ct) =>
        validity.ForAsync(OutboxValidityCategory.Broadcasts, ct);

    internal async Task<WhatsAppBroadcastResolution> ResolveAsync(Guid templateId, CancellationToken ct) =>
        Decide(await templates.FindAsync(false, templateId, ct), await broadcasts.ListSendingChannelsAsync(ct), clock.GetUtcNow().UtcDateTime);

    /// <summary>La misma regla para varias plantillas, con una sola lectura de los números (la pausa de una página).</summary>
    internal async Task<IReadOnlyDictionary<Guid, WhatsAppBroadcastResolution>> ResolveManyAsync(IReadOnlyCollection<Guid> templateIds,
        CancellationToken ct)
    {
        var resolutions = new Dictionary<Guid, WhatsAppBroadcastResolution>();
        if (templateIds.Count == 0) return resolutions;
        var channels = await broadcasts.ListSendingChannelsAsync(ct);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        foreach (var templateId in templateIds.Distinct())
            resolutions[templateId] = Decide(await templates.FindAsync(false, templateId, ct), channels, nowUtc);
        return resolutions;
    }

    /// <summary>Si la organización tiene números vigentes y todos pueden mandar: entonces ninguno frena la cola de una difusión.</summary>
    internal async Task<bool> AllConnectedAsync(CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var active = await broadcasts.ListSendingChannelsAsync(ct);
        return active.Count > 0 && active.All(channel => Status(channel, nowUtc) == WhatsAppNumberStatus.Connected);
    }

    /// <summary>
    /// La regla: el número con que sale la plantilla, en el orden en que se conectaron; o el error y, si es por los números,
    /// la pausa con el número que la frena.
    /// </summary>
    internal static WhatsAppBroadcastResolution Decide(WhatsAppTemplateRow? template, IReadOnlyList<WhatsAppBroadcastChannelRow> channels,
        DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(channels);
        // Falta un número, o que Meta termine de revisarla en la cuenta de alguno: las dos cosas se resuelven, así que la difusión
        // espera y nadie se da por perdido.
        if (channels.Count == 0 || template is { Status: WhatsAppTemplateStatus.Pending })
            return new(template, null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
        if (template is not { Status: WhatsAppTemplateStatus.Approved, HeaderFormat: null })
            return new(template, null, WhatsAppErrors.TemplateNotApproved, null, null);
        if (template.Category != WhatsAppTemplateCategory.Marketing)
            return new(template, null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
        if (!template.HasUnsubscribeButton)
            return new(template, null, WhatsAppErrors.BroadcastTemplateWithoutUnsubscribe, null, null);
        WhatsAppBroadcastResolution? blocked = null;
        var priority = int.MaxValue;
        foreach (var channel in channels)
        {
            var status = Status(channel, nowUtc);
            if (status == WhatsAppNumberStatus.Connected) return new(template, channel, null, null, null);
            var (rank, error, reason) = Blocked(channel, status);
            if (rank >= priority) continue;
            priority = rank;
            blocked = new(template, null, error, reason, channel);
        }
        return blocked ?? new(template, null, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable, null);
    }

    private static (int Rank, Error Error, WhatsAppBroadcastPauseReason Reason) Blocked(WhatsAppBroadcastChannelRow channel,
        WhatsAppNumberStatus status) => status switch
        {
            WhatsAppNumberStatus.ReconnectRequired => (0, WhatsAppErrors.ConversationReconnectRequired,
                WhatsAppBroadcastPauseReason.ChannelReconnectRequired),
            WhatsAppNumberStatus.Restricted => (1,
                WhatsAppErrors.ConversationNumberRestricted(channel.IsPermanentlyRestricted ? null : channel.RestrictedUntilUtc),
                WhatsAppBroadcastPauseReason.ChannelRestricted),
            WhatsAppNumberStatus.PaymentMissing => (2, WhatsAppErrors.ConversationPaymentRequired, WhatsAppBroadcastPauseReason.ChannelPaymentMissing),
            _ => (3, WhatsAppErrors.TemplateNotApproved, WhatsAppBroadcastPauseReason.ChannelUnavailable),
        };

    private static WhatsAppNumberStatus Status(WhatsAppBroadcastChannelRow channel, DateTime nowUtc) =>
        WhatsAppChannel.ResolveStatus(channel.Status, channel.RestrictedUntilUtc, channel.IsPermanentlyRestricted, nowUtc);
}

/// <summary>
/// Lo que decide la regla: con <see cref="Channel"/>, sale (y se puede reanudar); sin él, <see cref="Error"/> y, si la frenan
/// los números, <see cref="PauseReason"/> con el número que la frena (<see cref="Blocker"/>).
/// </summary>
internal readonly record struct WhatsAppBroadcastResolution(
    WhatsAppTemplateRow? Template,
    WhatsAppBroadcastChannelRow? Channel,
    Error? Error,
    WhatsAppBroadcastPauseReason? PauseReason,
    WhatsAppBroadcastChannelRow? Blocker);
