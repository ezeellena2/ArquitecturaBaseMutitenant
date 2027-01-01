using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
namespace ArquitecturaBaseMultitenant.Application.Models.Messaging;

/// <summary>
/// Resultado técnico seguro de un intento, como lo clasifica el transporte (ADR 0066): aceptación no significa entrega, y
/// <see cref="Uncertain"/> dice que pudo haber salido. No admite payload ni datos del destinatario.
/// </summary>
public sealed class OutboxDeliveryReceipt
{
    private OutboxDeliveryReceipt(OutboxAttemptOutcome outcome, string? providerMessageId, string? safeCode,
        string? providerScope, string? category, TimeSpan? deferDelay = null)
    {
        Outcome = outcome; ProviderMessageId = providerMessageId;
        SafeCode = safeCode; ProviderScope = providerScope; Category = category; DeferDelay = deferDelay;
    }
    public OutboxAttemptOutcome Outcome { get; }
    public bool IsAccepted => Outcome == OutboxAttemptOutcome.Accepted;
    public bool IsRetryable => Outcome == OutboxAttemptOutcome.Retry;
    public bool IsUncertain => Outcome == OutboxAttemptOutcome.Uncertain;
    public string? ProviderMessageId { get; }
    public string? SafeCode { get; }
    public string? ProviderScope { get; }
    public string? Category { get; }
    public TimeSpan? DeferDelay { get; }
    /// <summary>Ventana vigente que la pausa impidió aprovechar. La reserva debe seguir vigente al confirmar.</summary>
    public DateTime? PausedReplyExpiresAtUtc { get; private init; }
    public bool ExpiredBeforeSend { get; private init; }

    public static OutboxDeliveryReceipt ExpiredLocally(string safeCode, string? providerScope) =>
        new(OutboxAttemptOutcome.Rejected, null, RequireCode(safeCode), providerScope, null) { ExpiredBeforeSend = true };

    public static OutboxDeliveryReceipt Accepted(string? providerMessageId = null,
        string? providerScope = null, string? category = null) =>
        new(OutboxAttemptOutcome.Accepted, providerMessageId, null, providerScope, category);

    /// <summary>No salió: con <paramref name="retryable"/> vuelve a pendiente con su espera; sin él, falla.</summary>
    public static OutboxDeliveryReceipt Rejected(string safeCode, bool retryable, string? providerScope = null) =>
        new(retryable ? OutboxAttemptOutcome.Retry : OutboxAttemptOutcome.Rejected, null, RequireCode(safeCode), providerScope, null);

    /// <summary>No se sabe si salió: queda «Sin confirmar» y no se repite.</summary>
    public static OutboxDeliveryReceipt Uncertain(string safeCode) =>
        new(OutboxAttemptOutcome.Uncertain, null, RequireCode(safeCode), null, null);

    /// <summary>
    /// El canal lo posterga sin llamar al transporte (módulo apagado o tope de envío por segundo): vuelve a pendiente con su
    /// espera (o la por defecto de reintento si es null) y no gasta el intento.
    /// </summary>
    public static OutboxDeliveryReceipt Deferred(string safeCode, TimeSpan? deferDelay = null, DateTime? pausedReplyExpiresAtUtc = null)
    {
        if (deferDelay is { } wait && wait < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(deferDelay));
        if (pausedReplyExpiresAtUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("UTC expiry required.", nameof(pausedReplyExpiresAtUtc));
        return new(OutboxAttemptOutcome.Deferred, null, RequireCode(safeCode), null, null, deferDelay)
        {
            PausedReplyExpiresAtUtc = pausedReplyExpiresAtUtc,
        };
    }

    private static string RequireCode(string safeCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(safeCode);
        if (safeCode.Length > TextLimits.ShortName || safeCode.Any(value => !char.IsAsciiLetterOrDigit(value) && value != '.'))
            throw new ArgumentException("A static technical error code is required.", nameof(safeCode));
        return safeCode;
    }

    public override string ToString() => $"OutboxDeliveryReceipt ({Outcome})";
}
