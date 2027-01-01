using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Messaging;

/// <summary>
/// Conserva un envío cifrado hasta que el dispatcher lo confirme, agote sus reintentos, venza o quede «Sin confirmar»
/// (ADR 0066); no realiza el transporte. Lo que no se sabe si salió nunca se vuelve a reclamar.
/// </summary>
public sealed class OutboxMessage : Entity
{
    /// <summary>La reserva venció sin respuesta: el transporte pudo haber salido.</summary>
    public const string InterruptedCode = "Outbox.Delivery.Interrupted";

    /// <summary>Venció su plazo (<see cref="DiscardAfterUtc"/>) antes de salir.</summary>
    public const string ExpiredCode = "Outbox.Delivery.Expired";

    /// <summary>La versión que lo reclamó ya no le da intentos (un tope más bajo que el de quien lo reintentó).</summary>
    public const string ExhaustedCode = "Outbox.Delivery.LeaseExpired";

    /// <summary>Lo sacó de la cola quien lo encoló, antes de que saliera (una difusión que quedó en pausa).</summary>
    public const string RevokedCode = "Outbox.DestinationRevoked";
    public const string WithdrawnCode = "Outbox.Delivery.Withdrawn";

    /// <summary>Un HMAC-SHA256 en hexadecimal.</summary>
    public const int OrderingKeyMaxLength = 64;

    private OutboxMessage() { }

    public string Channel { get; private set; } = string.Empty;
    public Guid? UserId { get; private set; }
    public string EncryptedPayload { get; private set; } = string.Empty;
    public OutboxStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? NextAttemptAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }

    /// <summary>
    /// Cuándo llegó a un estado final, una sola vez: desde acá cuenta su retención (ADR 0062). Null mientras puede salir y en
    /// lo que cerró una versión que no la conocía.
    /// </summary>
    public DateTime? ClosedAtUtc { get; private set; }

    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseExpiresAtUtc { get; private set; }
    private bool? _deferredForPause;
    private bool? _expiredBeforeSend;
    public bool? DeferredForPause => _deferredForPause;
    public bool? ExpiredBeforeSend => _expiredBeforeSend;
    public string? ProviderMessageId { get; private set; }
    public string? LastErrorCode { get; private set; }

    /// <summary>El HMAC del destino que da el canal: lo anterior del mismo destino sale primero. Nunca el destino en claro.</summary>
    public string? OrderingKey { get; private set; }

    /// <summary>Lo que contesta sale antes que los avisos (ADR 0066 §6).</summary>
    public OutboxPriority Priority { get; private set; } = OutboxPriority.Notice;

    /// <summary>Desde este instante no se manda: se descarta con <see cref="ExpiredCode"/>, como un código que ya venció.</summary>
    public DateTime? DiscardAfterUtc { get; private set; }

    /// <summary>Organización dueña del envío cuando corresponde; reparte la cola con equidad entre organizaciones.</summary>
    public Guid? TenantId { get; private set; }

    public static OutboxMessage Enqueue(string channel, string encryptedPayload, DateTime nowUtc, Guid? userId = null,
        string? orderingKey = null, OutboxPriority priority = OutboxPriority.Notice, DateTime? discardAfterUtc = null,
        Guid? tenantId = null, DateTime? notBeforeUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedPayload);
        RequireUtc(nowUtc, nameof(nowUtc));
        if (discardAfterUtc is not { } discardAt)
            throw new ArgumentException("DiscardAfterUtc is required.", nameof(discardAfterUtc));
        RequireUtc(discardAt, nameof(discardAfterUtc));
        if (notBeforeUtc is { } notBefore) RequireUtc(notBefore, nameof(notBeforeUtc));
        if (orderingKey is not null && (orderingKey.Length is 0 or > OrderingKeyMaxLength))
            throw new ArgumentException("The ordering key must be a short technical hash.", nameof(orderingKey));
        if (!Enum.IsDefined(priority)) throw new ArgumentOutOfRangeException(nameof(priority));
        if (tenantId == Guid.Empty) throw new ArgumentException("The tenant id cannot be empty.", nameof(tenantId));

        return new OutboxMessage
        {
            Channel = channel,
            UserId = userId,
            EncryptedPayload = encryptedPayload,
            Status = OutboxStatus.Pending,
            CreatedAtUtc = nowUtc,
            NextAttemptAtUtc = notBeforeUtc is { } scheduledAt && scheduledAt > nowUtc ? scheduledAt : nowUtc,
            OrderingKey = orderingKey,
            Priority = priority,
            DiscardAfterUtc = discardAfterUtc,
            TenantId = tenantId,
        };
    }

    /// <summary>Comparte el turno de un envío que acaba de salir y tiene su propio plazo e intentos.</summary>
    public OutboxMessage ContinueWith(string encryptedPayload, DateTime nowUtc, DateTime discardAfterUtc)
    {
        if (Status != OutboxStatus.Sent || OrderingKey is null)
            throw new InvalidOperationException("Only a sent message with an ordering key can be continued.");

        var continuation = Enqueue(Channel, encryptedPayload, nowUtc, UserId, OrderingKey, Priority, discardAfterUtc, TenantId);
        // El padre ya quedó confirmado. Un microsegundo (la resolución del índice en PostgreSQL) hace que el UUID
        // de la continuación no la ponga detrás de otro envío que comparte el instante del original.
        continuation.CreatedAtUtc = CreatedAtUtc.Add(-TimeSpan.FromMicroseconds(1));
        return continuation;
    }

    /// <summary>Lo que ya terminó (enviado o «Sin confirmar») no se cancela: no queda nada por mandar.</summary>
    public void Cancel(DateTime nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (Status is OutboxStatus.Sent or OutboxStatus.Uncertain) return;
        Close(OutboxStatus.Cancelled, nowUtc);
    }

    /// <summary>
    /// Lo saca de la cola quien lo encoló, mientras no salió ni está reservado (una difusión que queda en pausa): queda
    /// cancelado y sin payload. Lo reservado pudo haber llegado al transporte, y lo que terminó no tiene nada por mandar.
    /// </summary>
    public bool TryWithdraw(DateTime nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (LeaseId is not null || Status is not (OutboxStatus.Pending or OutboxStatus.Failed) || NextAttemptAtUtc is null) return false;
        LastErrorCode = WithdrawnCode;
        Close(OutboxStatus.Cancelled, nowUtc);
        return true;
    }

    public bool IsDue(DateTime nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        return Status is OutboxStatus.Pending or OutboxStatus.Failed
            && NextAttemptAtUtc is { } dueAtUtc && nowUtc >= dueAtUtc
            && (LeaseExpiresAtUtc is null || LeaseExpiresAtUtc <= nowUtc);
    }

    /// <summary>
    /// Marca como fallido con <see cref="ExpiredCode"/> un mensaje sin lease activo cuyo <see cref="DiscardAfterUtc"/> ya venció.
    /// </summary>
    public bool TryExpire(DateTime nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (LeaseId is not null || Status is not (OutboxStatus.Pending or OutboxStatus.Failed) || NextAttemptAtUtc is null)
            return false;
        if (DiscardAfterUtc is not { } discardAtUtc || discardAtUtc > nowUtc)
            return false;
        LastErrorCode = ExpiredCode;
        Close(OutboxStatus.Failed, nowUtc);
        return true;
    }

    /// <summary>
    /// Cada reserva consume un intento. Una reserva anterior que venció sin respuesta deja el mensaje «Sin confirmar»: pudo
    /// haber salido, así que no se vuelve a reclamar. Lo que venció su plazo falla con <see cref="ExpiredCode"/> sin salir.
    /// </summary>
    public OutboxClaimResult TryClaim(Guid leaseId, DateTime nowUtc, TimeSpan leaseDuration, int maxAttempts)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (leaseId == Guid.Empty) throw new ArgumentException("A lease is required.", nameof(leaseId));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(leaseDuration, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        if (!IsDue(nowUtc)) return OutboxClaimResult.NotDue;
        if (LeaseId is not null)
        {
            // IsDue garantiza que la reserva venció: el intento anterior pudo haber llegado al transporte.
            MarkUncertain(InterruptedCode, nowUtc);
            return OutboxClaimResult.Interrupted;
        }
        if (TryExpire(nowUtc))
        {
            return OutboxClaimResult.Expired;
        }
        if (Attempts >= maxAttempts)
        {
            LastErrorCode = ExhaustedCode;
            Close(OutboxStatus.Failed, nowUtc);
            return OutboxClaimResult.Exhausted;
        }
        Attempts++;
        LeaseId = leaseId;
        LeaseExpiresAtUtc = nowUtc + leaseDuration;
        return OutboxClaimResult.Claimed;
    }

    /// <summary>
    /// Devuelve la reserva sin haber llamado al transporte (el apagado llegó antes): vuelve a pendiente, le toca enseguida a
    /// otra copia y no gasta el intento.
    /// </summary>
    public bool TryRelease(Guid leaseId)
    {
        if (LeaseId is null || LeaseId != leaseId || Status is not (OutboxStatus.Pending or OutboxStatus.Failed)
            || NextAttemptAtUtc is null) return false;
        Status = OutboxStatus.Pending;
        Attempts = Math.Max(0, Attempts - 1);
        ClearLease();
        return true;
    }

    /// <summary>
    /// Un lease vencido puede confirmar si nadie lo reclamó otra vez. Los resultados viejos no reviven filas: lo enviado, lo
    /// cancelado y lo «Sin confirmar» ya terminaron.
    /// </summary>
    public bool TryComplete(Guid leaseId, OutboxAttemptOutcome outcome, string? providerMessageId,
        string? safeCode, DateTime nowUtc, TimeSpan baseDelay, int maxAttempts, TimeSpan? deferDelay = null,
        DateTime? pausedReplyExpiresAtUtc = null, bool expiredBeforeSend = false)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        if (LeaseId is null || LeaseId != leaseId || Status is not (OutboxStatus.Pending or OutboxStatus.Failed)
            || NextAttemptAtUtc is null)
            return false;
        switch (outcome)
        {
            case OutboxAttemptOutcome.Accepted:
                LastErrorCode = null;
                ProviderMessageId = providerMessageId;
                MarkSent(nowUtc);
                return true;
            case OutboxAttemptOutcome.Rejected when safeCode == RevokedCode:
                LastErrorCode = safeCode;
                Cancel(nowUtc);
                return true;
            case OutboxAttemptOutcome.Uncertain:
                MarkUncertain(safeCode, nowUtc);
                return true;
            case OutboxAttemptOutcome.Deferred:
                // No llamó al transporte: devuelve el intento, como TryRelease, pero espera su turno.
                if (deferDelay is { } wait && wait < TimeSpan.Zero)
                    throw new ArgumentOutOfRangeException(nameof(deferDelay));
                if (LeaseExpiresAtUtc > nowUtc && DiscardAfterUtc > nowUtc && pausedReplyExpiresAtUtc > nowUtc)
                    _deferredForPause = true;
                LastErrorCode = safeCode;
                Status = OutboxStatus.Pending;
                Attempts = Math.Max(0, Attempts - 1);
                NextAttemptAtUtc = nowUtc.Add(deferDelay ?? baseDelay);
                ClearLease();
                return true;
            default:
                if (expiredBeforeSend && outcome == OutboxAttemptOutcome.Rejected && LeaseExpiresAtUtc > nowUtc)
                    _expiredBeforeSend = true;
                LastErrorCode = safeCode;
                EndFailure(nowUtc, baseDelay, outcome == OutboxAttemptOutcome.Retry ? maxAttempts : Attempts);
                ClearLease();
                return true;
        }
    }

    public void MarkSent(DateTime nowUtc)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        if (Status is not (OutboxStatus.Pending or OutboxStatus.Failed) || NextAttemptAtUtc is null)
        {
            throw new InvalidOperationException("The message cannot be sent in its current state.");
        }

        SentAtUtc = nowUtc;
        Close(OutboxStatus.Sent, nowUtc);
    }

    public void RecordFailure(DateTime nowUtc, TimeSpan baseDelay, int maxAttempts)
    {
        RequireUtc(nowUtc, nameof(nowUtc));
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(baseDelay, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxAttempts, 1);
        if (Status is not (OutboxStatus.Pending or OutboxStatus.Failed) || NextAttemptAtUtc is null)
        {
            throw new InvalidOperationException("The message cannot fail in its current state.");
        }

        Attempts++;
        EndFailure(nowUtc, baseDelay, maxAttempts);
    }

    /// <summary>Mientras le queden intentos vuelve a pendiente con su espera, que se duplica; sin intentos, no salió.</summary>
    private void EndFailure(DateTime nowUtc, TimeSpan baseDelay, int maxAttempts)
    {
        if (Attempts >= maxAttempts)
        {
            Close(OutboxStatus.Failed, nowUtc);
            return;
        }

        var delay = baseDelay;
        for (var attempt = 1; attempt < Attempts; attempt++)
        {
            delay *= 2;
        }

        Status = OutboxStatus.Pending;
        NextAttemptAtUtc = nowUtc.Add(delay);
    }

    private void MarkUncertain(string? safeCode, DateTime nowUtc)
    {
        LastErrorCode = safeCode;
        Close(OutboxStatus.Uncertain, nowUtc);
    }

    /// <summary>
    /// El paso a un estado final: se van el contenido, el próximo intento y la reserva, y queda la hora. Lo que ya había fallado
    /// para siempre y después se cancela conserva la suya: su retención no vuelve a empezar.
    /// </summary>
    private void Close(OutboxStatus status, DateTime nowUtc)
    {
        if (NextAttemptAtUtc is not null) ClosedAtUtc = nowUtc;
        Status = status;
        NextAttemptAtUtc = null;
        EncryptedPayload = string.Empty;
        ClearLease();
    }

    private void ClearLease() { LeaseId = null; LeaseExpiresAtUtc = null; }

    public override string ToString() => $"OutboxMessage {Id} ({Channel}, {Status})";

    private static void RequireUtc(DateTime instantUtc, string parameterName)
    {
        if (instantUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("The instant must be UTC.", parameterName);
        }
    }
}
