using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>
/// Lo que un estado de entrega o evento de cuenta/calidad de Meta le cambia a su número, dentro de la transacción del
/// webhook, sincronización o envío: contador del mes (decisión 8), falta de medio de pago (131042), token vencido (0/190/401),
/// restricciones de cuenta y calidad. Un número que deja de mandar, o vuelve, cambia por dónde salen las difusiones de su organización:
/// deja el aviso para mirarlas (trabajo 12).
/// </summary>
internal sealed class WhatsAppChannelUsageWriter(IWhatsAppChannelRepository channels, WhatsAppChannelAuditWriter audit,
    WhatsAppBroadcastTriggerIssuer broadcasts, ITimeZoneService zones, TimeProvider clock)
{
    internal const int PaymentRequiredError = 131042;

    /// <summary>Los números vigentes de la entrada, sin lock: un número que se desconecta en el medio solo pierde ese mensaje.</summary>
    internal async Task<IReadOnlyDictionary<string, WhatsAppChannel>> FindActiveAsync(IEnumerable<string> numbers, CancellationToken ct)
    {
        var active = new Dictionary<string, WhatsAppChannel>(StringComparer.Ordinal);
        foreach (var number in numbers.Distinct(StringComparer.Ordinal))
            if (await channels.GetActiveAsync(number, ct) is { } channel) active.Add(number, channel);
        return active;
    }

    /// <summary>Serializa los números de los estados del lote, después de los locks de cada mensaje, y devuelve los vigentes.</summary>
    internal async Task<IReadOnlyDictionary<string, WhatsAppChannel>> LockActiveAsync(IEnumerable<WhatsAppWebhookStatus> statuses, CancellationToken ct)
    {
        var active = new Dictionary<string, WhatsAppChannel>(StringComparer.Ordinal);
        foreach (var number in statuses.Select(value => value.PhoneNumberId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            await channels.LockNumberAsync(number, ct);
            if (await channels.GetActiveAsync(number, ct) is { } channel) active.Add(number, channel);
        }
        return active;
    }

    internal async Task RecordAsync(WhatsAppWebhookStatus status, bool firstDelivery, CancellationToken ct)
    {
        var paymentMissing = status is { Status: WhatsAppMessageStatus.Failed, ErrorCode: PaymentRequiredError };
        var tokenInvalid = status is { Status: WhatsAppMessageStatus.Failed, ErrorCode: 0 or 190 };
        if (!firstDelivery && !paymentMissing && !tokenInvalid) return;
        var channel = await channels.GetActiveAsync(status.PhoneNumberId, ct);
        if (channel is null) return;
        if (tokenInvalid) await ApplyReconnectRequiredAsync(channel, "WhatsApp connection expired (Meta webhook status)", ct);
        else if (paymentMissing) await ApplyPaymentMissingAsync(channel, ct);
        if (!firstDelivery) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var deliveredAtUtc = status.OccurredAtUtc > nowUtc ? nowUtc : status.OccurredAtUtc;
        var month = WhatsAppChannel.UsageMonth(zones.ConvertToLocal(deliveredAtUtc, channel.UsageTimeZoneId));
        var usage = await channels.GetUsageAsync(channel.Id, month, ct);
        if (usage is null)
        {
            usage = WhatsAppChannelUsage.Create(channel.Id, month);
            channels.Add(usage);
        }
        usage.RecordDelivered(status.PricingCategory, status.PricingType);
    }

    /// <summary>Marca sin medio de pago al número vigente que rechazó Meta con 131042, bajo su lock, y lo devuelve si cambió.</summary>
    internal async Task<WhatsAppChannel?> MarkPaymentMissingAsync(string phoneNumberId, CancellationToken ct)
    {
        await channels.LockNumberAsync(phoneNumberId, ct);
        if (await channels.GetActiveAsync(phoneNumberId, ct) is not { } channel || !await ApplyPaymentMissingAsync(channel, ct))
            return null;
        return channel;
    }

    /// <summary>Marca para reconectar al número vigente cuyo token rechazó Meta (0, 190 o 401), bajo su lock.</summary>
    internal async Task<WhatsAppChannel?> MarkReconnectRequiredAsync(string phoneNumberId, CancellationToken ct)
    {
        await channels.LockNumberAsync(phoneNumberId, ct);
        if (await channels.GetActiveAsync(phoneNumberId, ct) is not { } channel
            || !await ApplyReconnectRequiredAsync(channel, "WhatsApp connection expired (Meta rejected token)", ct))
            return null;
        return channel;
    }

    /// <summary>
    /// Marca para reconectar un canal puntual por id cuando falló su token en la sincronización de plantillas, bajo los locks de
    /// los números de su cuenta y el de la cuenta. Solo si sigue con el token que rechazó Meta: si se reconectó mientras Meta
    /// respondía, el token nuevo no está vencido.
    /// </summary>
    internal async Task<bool> MarkReconnectRequiredChannelAsync(string wabaId, Guid channelId, byte[] rejectedEncryptedToken,
        CancellationToken ct)
    {
        await channels.LockWabasWithNumbersAsync([wabaId], ct);
        var active = await channels.ListActiveByWabaAsync(wabaId, ct);
        var channel = active.FirstOrDefault(item => item.Id == channelId);
        if (channel is null || !channel.EncryptedToken.AsSpan().SequenceEqual(rejectedEncryptedToken)
            || !await ApplyReconnectRequiredAsync(channel, "WhatsApp connection expired (template sync)", ct))
            return false;
        return channel.OrganizationId is null;
    }

    /// <summary>
    /// Aplica restricciones de cuenta y cambios de calidad recibidos por webhook, bajo los locks de los números de cada cuenta y el
    /// de la cuenta (el orden de los demás escritores), y los eventos de cuenta en el orden de su hora: uno anterior al último
    /// aplicado no cambia nada.
    /// </summary>
    internal async Task<bool> ApplyAccountAndQualityUpdatesAsync(IReadOnlyList<WhatsAppWebhookAccountUpdate> accountUpdates,
        IReadOnlyList<WhatsAppWebhookQualityUpdate> qualityUpdates, CancellationToken ct)
    {
        if (accountUpdates.Count == 0 && qualityUpdates.Count == 0) return false;
        var wabaIds = accountUpdates.Select(update => update.WabaId)
            .Concat(qualityUpdates.Select(update => update.WabaId))
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var refreshPlatform = false;
        var organizations = new HashSet<Guid>();
        await channels.LockWabasWithNumbersAsync(wabaIds, ct);
        foreach (var wabaId in wabaIds)
        {
            var active = await channels.ListActiveByWabaAsync(wabaId, ct);
            if (active.Count == 0) continue;

            // OrderBy es estable: los que no traen hora quedan en el orden en que llegaron.
            foreach (var update in accountUpdates.Where(item => item.WabaId == wabaId).OrderBy(item => item.OccurredAtUtc ?? DateTime.MinValue))
            {
                foreach (var channel in active)
                {
                    var before = channel.Status;
                    if (!channel.ApplyAccountEvent(update.Event == WhatsAppWebhookAccountEvent.RestrictionApplied, update.IsPermanent,
                        update.RestrictionUntilUtc, update.OccurredAtUtc, nowUtc)) continue;
                    channels.MarkUpdated(channel);
                    audit.Record(channel,
                        update.Event == WhatsAppWebhookAccountEvent.RestrictionApplied
                            ? "WhatsApp account restricted by Meta"
                            : "WhatsApp account restriction cleared by Meta",
                        WhatsAppChannelAuditWriter.Status(before, channel.Status), bySystem: true);
                    refreshPlatform |= channel.OrganizationId is null;
                    if (channel.OrganizationId is { } organizationId) organizations.Add(organizationId);
                }
            }

            foreach (var update in qualityUpdates.Where(item => item.WabaId == wabaId))
            {
                foreach (var channel in MatchQualityTargets(active, update))
                {
                    // Meta avisa por acá también cuando le sube o le baja el tope diario, sin que cambie nada de lo que se guarda.
                    if (channel.OrganizationId is { } organizationId) organizations.Add(organizationId);
                    var beforeRating = channel.QualityRating;
                    var beforeFlagged = channel.QualityFlagged;
                    var beforeMarks = (channel.QualityRatingEventAtUtc, channel.QualityFlagEventAtUtc);
                    var changed = channel.ApplyQuality(update.QualityRating, update.Flagged, update.OccurredAtUtc);
                    // Una hora que avanza sin cambiar el valor también se guarda: si no, un aviso viejo de ese campo
                    // que llegue después lo pisaría (KAN-676). El número exige su evento de seguridad con cualquier
                    // cambio guardado, así que ese guardado también lo registra, con las horas como evidencia.
                    if (!changed && beforeMarks == (channel.QualityRatingEventAtUtc, channel.QualityFlagEventAtUtc)) continue;
                    channels.MarkUpdated(channel);
                    var changes = new SecurityEventChanges();
                    changes.AddEnum("whatsappQualityRating", beforeRating, channel.QualityRating);
                    changes.AddBoolean("whatsappQualityFlagged", beforeFlagged, channel.QualityFlagged);
                    changes.AddUtc("whatsappQualityRatingEventAtUtc", beforeMarks.QualityRatingEventAtUtc, channel.QualityRatingEventAtUtc);
                    changes.AddUtc("whatsappQualityFlagEventAtUtc", beforeMarks.QualityFlagEventAtUtc, channel.QualityFlagEventAtUtc);
                    audit.Record(channel, "WhatsApp number quality updated by Meta", changes, bySystem: true);
                    refreshPlatform |= changed && channel.OrganizationId is null;
                }
            }
        }
        foreach (var organizationId in organizations) await broadcasts.RecheckAsync(organizationId, ct);
        return refreshPlatform;
    }

    private static IEnumerable<WhatsAppChannel> MatchQualityTargets(IReadOnlyList<WhatsAppChannel> active, WhatsAppWebhookQualityUpdate update)
    {
        if (!string.IsNullOrWhiteSpace(update.PhoneNumberId))
            return active.Where(channel => channel.PhoneNumberId == update.PhoneNumberId);
        var digits = Digits(update.DisplayNumber);
        if (digits.Length == 0) return [];
        var exact = active.Where(channel => Digits(channel.DisplayNumber) == digits).ToArray();
        if (exact.Length > 0) return exact;
        var normalized = NormalizeArgentineDigits(digits);
        return active.Where(channel => NormalizeArgentineDigits(Digits(channel.DisplayNumber)) == normalized);
    }

    private static string Digits(string? value) =>
        string.IsNullOrWhiteSpace(value) ? string.Empty : new string([.. value.Where(char.IsAsciiDigit)]);

    private static string NormalizeArgentineDigits(string digits) =>
        digits.StartsWith("549", StringComparison.Ordinal) ? "54" + digits[3..] : digits;

    private async Task<bool> ApplyPaymentMissingAsync(WhatsAppChannel channel, CancellationToken ct)
    {
        var before = channel.Status;
        if (!channel.ApplyPayment(false, clock.GetUtcNow().UtcDateTime)) return false;
        channels.MarkUpdated(channel);
        audit.Record(channel, "WhatsApp number without payment method (Meta 131042)",
            WhatsAppChannelAuditWriter.Status(before, channel.Status), bySystem: true);
        await broadcasts.RecheckAsync(channel.OrganizationId, ct);
        return true;
    }

    private async Task<bool> ApplyReconnectRequiredAsync(WhatsAppChannel channel, string reason, CancellationToken ct)
    {
        var before = channel.Status;
        if (!channel.MarkReconnectRequired()) return false;
        channels.MarkUpdated(channel);
        audit.Record(channel, reason, WhatsAppChannelAuditWriter.Status(before, channel.Status), bySystem: true);
        await broadcasts.RecheckAsync(channel.OrganizationId, ct);
        return true;
    }
}
