using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Una difusión de la organización (ADR 0038): una plantilla Marketing aprobada a los contactos que aceptan promociones,
/// todos o los de una etiqueta. Se programa o sale enseguida y se puede cancelar programada o en pausa. Guarda la
/// plantilla, sus valores, la cantidad de destinatarios y el costo estimado con que se creó, para mostrarla y duplicarla.
/// </summary>
public sealed class WhatsAppBroadcast : Entity, ITenantOwned, IVersioned, IAuditable
{
    private List<string> _variables = [];

    private WhatsAppBroadcast() { }

    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Guid TemplateId { get; private set; }
    public string TemplateName { get; private set; } = string.Empty;
    public IReadOnlyList<string> Variables => _variables.AsReadOnly();
    public WhatsAppAudienceKind AudienceKind { get; private set; }
    public string? AudienceTag { get; private set; }
    public WhatsAppBroadcastStatus Status { get; private set; }
    public DateTime? ScheduledAtUtc { get; private set; }
    public DateTime? WindowStartUtc { get; private set; }
    public DateTime? SendUntilUtc { get; private set; }
    public DateTime? EffectiveSendUntilUtc { get; private set; }
    public int ScheduleRevision { get; private set; }
    public bool WindowFull { get; private set; }
    public DateTime? StartedAtUtc { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public Guid? PausedChannelId { get; private set; }
    public WhatsAppBroadcastPauseReason? PausedReason { get; private set; }
    public WhatsAppBroadcastPauseReason? PausedChannelReason { get; private set; }
    public DateTime? PausedAtUtc { get; private set; }
    public int Recipients { get; private set; }
    public decimal EstimatedCostAmount { get; private set; }
    public string EstimatedCostCurrency { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid? CreatedBy { get; private set; }
    public DateTime? ModifiedAtUtc { get; private set; }
    public Guid? ModifiedBy { get; private set; }

    public Money EstimatedCost => new(EstimatedCostAmount, CurrencyCode.Create(EstimatedCostCurrency).Value);

    public static WhatsAppBroadcast Create(string name, Guid templateId, string templateName, IEnumerable<string> variables, WhatsAppAudienceKind kind,
        string? tag, DateTime? scheduledAtUtc, int recipients, Money estimatedCost)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(templateName);
        ArgumentNullException.ThrowIfNull(estimatedCost);
        if (name.Trim().Length > TextLimits.ShortName) throw new ArgumentException("The name is too long.", nameof(name));
        if (templateId == Guid.Empty) throw new ArgumentException("A template is required.", nameof(templateId));
        if (!Enum.IsDefined(kind) || (kind == WhatsAppAudienceKind.Tag) != tag is { Length: > 0 }) throw new ArgumentException("Invalid audience.", nameof(tag));
        if (scheduledAtUtc is { Kind: not DateTimeKind.Utc }) throw new ArgumentException("UTC required.", nameof(scheduledAtUtc));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(recipients);
        var values = variables.ToList();
        if (values.Count > WhatsAppFeature.MaxTemplateVariables || values.Any(value => value is not { Length: > 0 and <= WhatsAppTextLimits.TemplateVariable }))
            throw new ArgumentException("Invalid variables.", nameof(variables));
        return new WhatsAppBroadcast
        {
            Name = name.Trim(),
            TemplateId = templateId,
            TemplateName = templateName,
            _variables = values,
            AudienceKind = kind,
            AudienceTag = tag?.Trim(),
            Status = WhatsAppBroadcastStatus.Scheduled,
            ScheduledAtUtc = scheduledAtUtc,
            Recipients = recipients,
            EstimatedCostAmount = estimatedCost.Amount,
            EstimatedCostCurrency = estimatedCost.Currency.Value,
        };
    }

    /// <summary>Instala una sola vez el plazo elegido y el tope vigente al aceptar la campaña.</summary>
    public Result ConfigureWindow(DateTime startUtc, DateTime? sendUntilUtc, TimeSpan validity)
    {
        if (ScheduleRevision != 0 || WindowStartUtc is not null || Status != WhatsAppBroadcastStatus.Scheduled
            || ScheduledAtUtc is { } scheduled && scheduled != startUtc)
            return Result.Failure(WhatsAppErrors.BroadcastInvalidWindow);
        return SetWindow(startUtc, sendUntilUtc, validity);
    }

    /// <summary>Las filas anteriores usan la fecha original. Una referencia desconocida impide autorizar envíos.</summary>
    private DateTime? OriginalStartUtc() =>
        WindowStartUtc ?? ScheduledAtUtc ?? (CreatedAtUtc == default ? null : CreatedAtUtc);

    public DateTime? EffectiveDeadlineUtc(TimeSpan validity)
    {
        if (OriginalStartUtc() is not { } start || PlatformLimitUtc(start, validity) is not { } limit) return null;
        if (SendUntilUtc is { } chosen && chosen < limit) limit = chosen;
        return EffectiveSendUntilUtc is { } previous && previous < limit ? previous : limit;
    }

    public bool IsWindowExpired(DateTime nowUtc, TimeSpan validity)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return EffectiveDeadlineUtc(validity) is not { } end || nowUtc >= end;
    }

    /// <summary>Una reducción queda firme en esta revisión aunque Plataforma vuelva a ampliar su vigencia.</summary>
    public void TightenWindow(TimeSpan validity)
    {
        WindowStartUtc ??= OriginalStartUtc();
        if (EffectiveDeadlineUtc(validity) is { } deadline) EffectiveSendUntilUtc = deadline;
    }

    public bool IsDue(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        return Status is WhatsAppBroadcastStatus.Sending or WhatsAppBroadcastStatus.Scheduled
            && !WindowFull && (OriginalStartUtc() is not { } start || start <= nowUtc)
            && (EffectiveSendUntilUtc is not { } end || nowUtc < end);
    }

    public void MarkWindowFull() => WindowFull = true;

    public void ClearWindowFull() => WindowFull = false;

    public void ExpireWindow(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Status is WhatsAppBroadcastStatus.Cancelled or WhatsAppBroadcastStatus.Sent
            || PausedReason == WhatsAppBroadcastPauseReason.WindowExpired || nowUtc < EffectiveSendUntilUtc) return;
        PausedChannelReason ??= PausedReason;
        Status = WhatsAppBroadcastStatus.Paused;
        PausedReason = WhatsAppBroadcastPauseReason.WindowExpired;
        PausedAtUtc ??= nowUtc;
    }

    public Result Reschedule(DateTime scheduledAtUtc, DateTime? sendUntilUtc, TimeSpan validity)
    {
        if (Status != WhatsAppBroadcastStatus.Paused || PausedReason != WhatsAppBroadcastPauseReason.WindowExpired)
            return Result.Failure(WhatsAppErrors.BroadcastNotPaused);
        if (scheduledAtUtc <= PausedAtUtc || scheduledAtUtc < EffectiveSendUntilUtc)
            return Result.Failure(WhatsAppErrors.BroadcastInvalidWindow);
        var configured = SetWindow(scheduledAtUtc, sendUntilUtc, validity);
        if (configured.IsFailure) return configured;
        ScheduledAtUtc = scheduledAtUtc;
        Status = WhatsAppBroadcastStatus.Scheduled;
        StartedAtUtc = null;
        SentAtUtc = null;
        ClearPause();
        ClearWindowFull();
        return Result.Success();
    }

    private Result SetWindow(DateTime startUtc, DateTime? sendUntilUtc, TimeSpan validity)
    {
        if (PlatformLimitUtc(startUtc, validity) is not { } limit || ScheduleRevision == int.MaxValue
            || sendUntilUtc is { } chosen && (chosen.Kind != DateTimeKind.Utc || chosen <= startUtc || chosen > limit))
            return Result.Failure(WhatsAppErrors.BroadcastInvalidWindow);
        WindowStartUtc = startUtc;
        SendUntilUtc = sendUntilUtc;
        EffectiveSendUntilUtc = sendUntilUtc ?? limit;
        ScheduleRevision++;
        return Result.Success();
    }

    private static DateTime? PlatformLimitUtc(DateTime startUtc, TimeSpan validity) =>
        startUtc != default && startUtc.Kind == DateTimeKind.Utc && validity > TimeSpan.Zero && validity <= DateTime.MaxValue - startUtc
            ? startUtc.Add(validity) : null;

    public void Start(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Status != WhatsAppBroadcastStatus.Scheduled || !IsDue(nowUtc)) return;
        Status = WhatsAppBroadcastStatus.Sending; StartedAtUtc = nowUtc;
    }

    public void Finish(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Status is WhatsAppBroadcastStatus.Sent or WhatsAppBroadcastStatus.Cancelled or WhatsAppBroadcastStatus.Paused) return;
        Status = WhatsAppBroadcastStatus.Sent; StartedAtUtc ??= nowUtc; SentAtUtc = nowUtc;
    }

    /// <summary>Al conciliar el último envío en vuelo, sin pendientes ni encolados, también puede cerrar una pausa por plazo.</summary>
    public void FinishAfterSettlement(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Status == WhatsAppBroadcastStatus.Paused && PausedReason == WhatsAppBroadcastPauseReason.WindowExpired)
        {
            Status = WhatsAppBroadcastStatus.Sending;
            ClearPause();
        }
        if (Status == WhatsAppBroadcastStatus.Sending) Finish(nowUtc);
    }

    /// <summary>
    /// Solo el legado podía figurar enviado con destinatarios todavía en cola. Las revisiones nuevas cierran tras conciliar.
    /// </summary>
    public void Reopen()
    {
        if (Status != WhatsAppBroadcastStatus.Sent || ScheduleRevision != 0) return;
        ClearWindowFull();
        Status = WhatsAppBroadcastStatus.Sending; SentAtUtc = null;
    }

    public void Pause(Guid? channelId, WhatsAppBroadcastPauseReason reason, DateTime nowUtc)
    {
        if (!Enum.IsDefined(reason)) throw new ArgumentOutOfRangeException(nameof(reason));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (channelId == Guid.Empty) throw new ArgumentException("Empty channel id.", nameof(channelId));
        if (Status == WhatsAppBroadcastStatus.Cancelled || Status == WhatsAppBroadcastStatus.Sent && ScheduleRevision != 0) return;
        if (reason == WhatsAppBroadcastPauseReason.WindowExpired)
        {
            ExpireWindow(nowUtc);
            return;
        }
        if (Status == WhatsAppBroadcastStatus.Paused && PausedChannelId == channelId && PausedReason == reason) return;
        PausedChannelId = channelId;
        PausedChannelReason = reason;
        if (PausedReason == WhatsAppBroadcastPauseReason.WindowExpired) return;
        Status = WhatsAppBroadcastStatus.Paused;
        StartedAtUtc ??= nowUtc;
        SentAtUtc = null;
        PausedReason = reason;
        PausedAtUtc ??= nowUtc;
    }

    public Result Resume(DateTime nowUtc, TimeSpan validity)
    {
        if (IsWindowExpired(nowUtc, validity)) return Result.Failure(WhatsAppErrors.BroadcastWindowExpired);
        TightenWindow(validity);
        return Resume();
    }

    public Result Resume()
    {
        if (Status != WhatsAppBroadcastStatus.Paused) return Result.Failure(WhatsAppErrors.BroadcastNotPaused);
        if (PausedReason == WhatsAppBroadcastPauseReason.WindowExpired) return Result.Failure(WhatsAppErrors.BroadcastWindowExpired);
        Status = WhatsAppBroadcastStatus.Sending;
        ClearPause();
        return Result.Success();
    }

    public Result Cancel()
    {
        if (Status is not (WhatsAppBroadcastStatus.Scheduled or WhatsAppBroadcastStatus.Paused))
            return Result.Failure(WhatsAppErrors.BroadcastNotCancellable);
        Status = WhatsAppBroadcastStatus.Cancelled;
        ClearPause();
        return Result.Success();
    }

    private void ClearPause()
    {
        PausedChannelId = null;
        PausedChannelReason = null;
        PausedReason = null;
        PausedAtUtc = null;
    }
}

/// <summary>
/// Un destinatario de una difusión. Queued vincula el encargo de una revisión. Sent requiere aceptación del proveedor.
/// Los registros anteriores a las ventanas guardaban Sent desde el encolado y se distinguen por QueuedAtUtc nulo.
/// </summary>
public sealed class WhatsAppBroadcastRecipient : Entity, ITenantOwned
{
    private WhatsAppBroadcastRecipient() { }

    public Guid TenantId { get; private set; }
    public Guid BroadcastId { get; private set; }
    public Guid CustomerId { get; private set; }
    public string WaId { get; private set; } = string.Empty;
    public WhatsAppRecipientStatus Status { get; private set; }
    public Guid? OutboxMessageId { get; private set; }
    public string? FailureReason { get; private set; }
    /// <summary>Cuándo tomó su lugar en el cupo diario. Lo devuelve lo que termina en la cola sin haber llegado a Meta.</summary>
    public DateTime? QueuedAtUtc { get; private set; }
    public int ScheduleRevision { get; private set; }
    public DateTime? SentAtUtc { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }

    public static WhatsAppBroadcastRecipient Create(Guid broadcastId, Guid customerId, PhoneNumber waId, DateTime nowUtc) => new()
    {
        BroadcastId = broadcastId,
        CustomerId = customerId,
        WaId = waId.Value,
        Status = WhatsAppRecipientStatus.Pending,
        ChangedAtUtc = nowUtc,
    };

    public void MarkQueued(Guid outboxMessageId, DateTime nowUtc, int scheduleRevision)
    {
        if (outboxMessageId == Guid.Empty) throw new ArgumentException("An outbox message is required.", nameof(outboxMessageId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        ArgumentOutOfRangeException.ThrowIfNegative(scheduleRevision);
        if (Status != WhatsAppRecipientStatus.Pending || scheduleRevision < ScheduleRevision) return;
        Status = WhatsAppRecipientStatus.Queued;
        OutboxMessageId = outboxMessageId;
        QueuedAtUtc = nowUtc;
        ScheduleRevision = scheduleRevision;
        ChangedAtUtc = nowUtc;
    }

    public bool MarkAccepted(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Status is not (WhatsAppRecipientStatus.Queued or WhatsAppRecipientStatus.Uncertain)) return false;
        QueuedAtUtc ??= SentAtUtc;
        Status = WhatsAppRecipientStatus.Sent;
        SentAtUtc ??= nowUtc;
        FailureReason = null;
        ChangedAtUtc = nowUtc > ChangedAtUtc ? nowUtc : ChangedAtUtc;
        return true;
    }

    /// <summary>Representación anterior a las ventanas. Las altas nuevas usan MarkQueued y MarkAccepted.</summary>
    public void MarkSent(Guid outboxMessageId, DateTime nowUtc)
    {
        if (Status != WhatsAppRecipientStatus.Pending) return;
        Status = WhatsAppRecipientStatus.Sent; OutboxMessageId = outboxMessageId; SentAtUtc = nowUtc; ChangedAtUtc = nowUtc;
    }

    /// <summary>
    /// Su mensaje salió de la cola sin llegar a Meta (el módulo se apagó): vuelve a pendiente, sin el envío ni su fecha, y la
    /// difusión lo manda cuando le toque. Si escribió mientras tanto, no fue una respuesta a esta difusión.
    /// </summary>
    public void ReturnToPending(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        // Solo tras confirmar el retiro sin llamada. El legado podía marcar una respuesta antes de que saliera el mensaje.
        var legacy = QueuedAtUtc is null && Status is WhatsAppRecipientStatus.Sent or WhatsAppRecipientStatus.Replied;
        if (Status != WhatsAppRecipientStatus.Queued && !legacy) return;
        QueuedAtUtc = null;
        Status = WhatsAppRecipientStatus.Pending; OutboxMessageId = null; SentAtUtc = null; ChangedAtUtc = nowUtc;
    }

    public void MarkReplied(DateTime nowUtc)
    {
        if (Status is not (WhatsAppRecipientStatus.Sent or WhatsAppRecipientStatus.Delivered or WhatsAppRecipientStatus.Read
            or WhatsAppRecipientStatus.Uncertain)) return;
        Status = WhatsAppRecipientStatus.Replied; ChangedAtUtc = nowUtc > ChangedAtUtc ? nowUtc : ChangedAtUtc;
    }

    public void MarkUnsubscribed(DateTime nowUtc)
    {
        if (Status is WhatsAppRecipientStatus.Unsubscribed or WhatsAppRecipientStatus.Failed) return;
        ReleaseUnsentPlace();
        Status = WhatsAppRecipientStatus.Unsubscribed; ChangedAtUtc = nowUtc > ChangedAtUtc ? nowUtc : ChangedAtUtc;
    }

    public void Fail(string reason, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Status != WhatsAppRecipientStatus.Pending) return;
        Status = WhatsAppRecipientStatus.Failed; FailureReason = TruncateReason(reason); ChangedAtUtc = nowUtc;
    }

    /// <summary>
    /// Meta informó por webhook que el envío falló. Como al consolidar, la falla solo pisa lo que salió sin entrega confirmada
    /// (enviado o «Sin confirmar»): un <c>failed</c> tardío no le saca entregado ni leído, ni pisa respuesta o baja.
    /// </summary>
    public void ApplyDeliveryFailure(string reason, DateTime nowUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        TryFail(reason, nowUtc);
    }

    /// <summary>Propaga entrega o lectura de Meta sin retroceder nunca ni pisar respuesta, baja o fallo.</summary>
    public bool ApplyDelivery(WhatsAppRecipientStatus status, DateTime changedAtUtc)
    {
        if (changedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(changedAtUtc));
        if (status is WhatsAppRecipientStatus.Delivered or WhatsAppRecipientStatus.Read)
            MarkAccepted(changedAtUtc);
        if (status == WhatsAppRecipientStatus.Delivered && Status == WhatsAppRecipientStatus.Sent)
        {
            Status = WhatsAppRecipientStatus.Delivered;
            FailureReason = null;
            ChangedAtUtc = changedAtUtc > ChangedAtUtc ? changedAtUtc : ChangedAtUtc;
            return true;
        }
        if (status == WhatsAppRecipientStatus.Read && Status is WhatsAppRecipientStatus.Sent or WhatsAppRecipientStatus.Delivered)
        {
            Status = WhatsAppRecipientStatus.Read;
            FailureReason = null;
            ChangedAtUtc = changedAtUtc > ChangedAtUtc ? changedAtUtc : ChangedAtUtc;
            return true;
        }
        return false;
    }

    /// <summary>Consolida el último estado conocido desde el outbox y sus eventos de entrega antes de purgarlos.</summary>
    public bool ConsolidateOutbox(WhatsAppRecipientStatus status, DateTime changedAtUtc, string? failureReason = null)
    {
        if (changedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(changedAtUtc));
        if (status == WhatsAppRecipientStatus.Sent) return MarkAccepted(changedAtUtc);
        if (status == WhatsAppRecipientStatus.Uncertain)
        {
            if (Status != WhatsAppRecipientStatus.Queued && (Status != WhatsAppRecipientStatus.Sent || QueuedAtUtc is not null)) return false;
            Status = WhatsAppRecipientStatus.Uncertain;
            FailureReason = null;
            ChangedAtUtc = changedAtUtc > ChangedAtUtc ? changedAtUtc : ChangedAtUtc;
            return true;
        }
        if (status == WhatsAppRecipientStatus.Failed)
        {
            if (FailedBeforeReachingMeta(failureReason)) ReleaseUnsentPlace();
            return TryFail(string.IsNullOrWhiteSpace(failureReason) ? WhatsAppSendFailures.Rejected : failureReason, changedAtUtc);
        }
        return ApplyDelivery(status, changedAtUtc);
    }

    /// <summary>
    /// Los motivos que prueban que no se llamó a Meta: venció, su número ya no estaba, su plantilla dejó de servir o salió de la cola. Lo
    /// que Meta rechaza en el momento conserva su lugar: con la cuenta bloqueada rechaza a todos, y devolverlo mandaría otra tanda en cada
    /// vuelta hasta terminar la audiencia.
    /// </summary>
    private static bool FailedBeforeReachingMeta(string? reason) =>
        reason is OutboxMessage.ExpiredCode or OutboxMessage.WithdrawnCode or WhatsAppSendFailures.ReadOnly
            or WhatsAppSendFailures.TemplateUnavailable;

    /// <summary>
    /// Lo que todavía estaba en la cola deja libre su lugar del cupo diario. Lo aceptado y lo «Sin confirmar» ya no están en la cola y
    /// lo conservan, igual que la falla que avisa Meta, que antes tuvo que recibirlo.
    /// </summary>
    private void ReleaseUnsentPlace()
    {
        if (Status == WhatsAppRecipientStatus.Queued) QueuedAtUtc = null;
    }

    /// <summary>La falla de Meta solo se aplica mientras no haya entrega confirmada.</summary>
    private bool TryFail(string reason, DateTime changedAtUtc)
    {
        if (Status is not (WhatsAppRecipientStatus.Queued or WhatsAppRecipientStatus.Sent or WhatsAppRecipientStatus.Uncertain)) return false;
        Status = WhatsAppRecipientStatus.Failed;
        FailureReason = TruncateReason(reason);
        ChangedAtUtc = changedAtUtc > ChangedAtUtc ? changedAtUtc : ChangedAtUtc;
        return true;
    }

    private static string TruncateReason(string reason) => reason.Length > TextLimits.ShortName ? reason[..TextLimits.ShortName] : reason;
}
