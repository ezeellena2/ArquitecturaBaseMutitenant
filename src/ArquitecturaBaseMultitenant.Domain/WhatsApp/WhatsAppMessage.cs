using ArquitecturaBaseMultitenant.Domain.Common;
namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Entrada durable y metadatos Meta; Authentication nunca conserva contenido, OTP o enlaces.</summary>
public sealed class WhatsAppMessage : Entity, IVersioned, IGrowsWithoutBound
{
    public const int MaxProtectedFlowResponseBytes = 96 * 1024;
    public const string LocationContentType = "location";
    public const string ContactContentType = "contacts";
    public const string InboundEventType = "inbound";
    public const string EchoEventType = "echo";
    /// <summary>El motivo de un <c>status: failed</c> de un número de organización, que la cola lleva a sus tablas (B5).</summary>
    public const string DeliveryFailureEventType = "delivery_failure";
    public const string DeliveryDeliveredEventType = "delivery_delivered";
    public const string DeliveryReadEventType = "delivery_read";

    private WhatsAppMessage() { PhoneNumberId = string.Empty; Wamid = string.Empty; EventType = string.Empty; }
    public string PhoneNumberId { get; private set; }
    public string Wamid { get; private set; }
    public string EventType { get; private set; }
    public Guid? ContactId { get; private set; }
    public Guid? OutboxMessageId { get; private set; }
    public Guid? OriginalUserId { get; private set; }
    public Guid? OriginalMethodId { get; private set; }
    public string? ReplyId { get; private set; }
    /// <summary>El número que lo recibió o lo mandó (E11); null en las filas anteriores, que son del número de Plataforma.</summary>
    public Guid? ChannelId { get; private set; }
    /// <summary>El tipo de contenido que no es texto (foto, audio, documento…), sin el archivo.</summary>
    public string? ContentType { get; private set; }
    public WhatsAppMessageDirection Direction { get; private set; }
    public WhatsAppMessageKind Kind { get; private set; }
    public WhatsAppMessageStatus Status { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime? ProcessedAtUtc { get; private set; }
    public string? EncryptedText { get; private set; }
    /// <summary>El código de <see cref="WhatsAppSendFailures"/> de un fallo que la cola todavía tiene que anotar.</summary>
    public string? FailureReason { get; private set; }
    /// <summary>El nombre del perfil de WhatsApp del remitente, cifrado como el texto (C14 de la E12): lo toma la entrada y se vacía con él.</summary>
    public string? EncryptedProfileName { get; private set; }
    /// <summary>El <c>response_json</c> cifrado de un <c>interactive.nfm_reply</c> (hasta 24 KiB, E14 §3 y B9); lo borra la retención tras procesarse.</summary>
    public string? ProtectedFlowResponse { get; private set; }
    public string? MediaId { get; private set; }
    public string? MediaMimeType { get; private set; }
    public string? MediaSha256 { get; private set; }
    public string? EncryptedFileName { get; private set; }
    public int Attempts { get; private set; }
    public Guid? LeaseId { get; private set; }
    public DateTime? LeaseUntilUtc { get; private set; }
    private bool? _deferredForPause;
    public bool? DeferredForPause => _deferredForPause;
    public DateTime? NextAttemptAtUtc { get; private set; }
    public uint Version { get; private set; }

    /// <summary>Eco de un mensaje enviado desde la app WhatsApp Business del celular en coexistencia (B10).</summary>
    public bool IsEcho => Direction == WhatsAppMessageDirection.Outbound && EventType == EchoEventType;

    /// <summary>Un fallo informado por Meta para un mensaje de una organización, que se anota dentro de su alcance (B5).</summary>
    public bool IsDeliveryFailure => Direction == WhatsAppMessageDirection.Outbound && EventType == DeliveryFailureEventType;

    /// <summary>Un cambio de entrega (<c>delivered</c>, <c>read</c> o <c>failed</c>) de una organización en la cola durable.</summary>
    public bool IsDeliveryStatus => Direction == WhatsAppMessageDirection.Outbound
        && EventType is DeliveryFailureEventType or DeliveryDeliveredEventType or DeliveryReadEventType;

    /// <summary>Respuesta interactiva de un Flow de WhatsApp (<c>interactive.nfm_reply</c>, E14 §6.7); nunca pasa por el bot.</summary>
    public bool IsFlowReply => Direction == WhatsAppMessageDirection.Inbound && ProtectedFlowResponse is not null;

    /// <summary>
    /// La respuesta de un Flow que perdió su contenido y su contacto en la cola, porque se borró la cuenta o se quitó el teléfono de quien
    /// la mandó (<see cref="ClearPersonalData"/>). Ya no se puede guardar, y su envío todavía la espera: hay que cerrarla como respuesta.
    /// Un botón o una lista conservan qué se eligió en <see cref="ReplyId"/>.
    /// </summary>
    public bool IsErasedFlowReply => Direction == WhatsAppMessageDirection.Inbound && Kind == WhatsAppMessageKind.Interactive
        && ChannelId is not null && ContactId is null && ReplyId is null && ProtectedFlowResponse is null;

    /// <summary>
    /// Si esta fila pasa por la cola durable de entrada: un mensaje entrante, un eco desde el celular o el estado de entrega
    /// de un mensaje de una organización.
    /// </summary>
    public bool IsQueuedInbound => (Direction == WhatsAppMessageDirection.Inbound && EventType == InboundEventType) || IsEcho
        || IsDeliveryStatus;

    public static WhatsAppMessage Create(string phoneNumberId, string wamid, string eventType,
        WhatsAppMessageDirection direction, WhatsAppMessageKind kind, WhatsAppMessageStatus status,
        DateTime occurredAtUtc, DateTime receivedAtUtc, Guid? contactId = null,
        string? encryptedText = null, Guid? outboxMessageId = null, Guid? originalUserId = null,
        Guid? originalMethodId = null, string? replyId = null, Guid? channelId = null, string? contentType = null,
        string? encryptedProfileName = null, string? protectedFlowResponse = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(phoneNumberId);
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);
        if (occurredAtUtc.Kind != DateTimeKind.Utc || receivedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("UTC required.");
        if (kind == WhatsAppMessageKind.Authentication && (encryptedText is not null || encryptedProfileName is not null || protectedFlowResponse is not null))
            throw new ArgumentException("Authentication messages contain metadata only.", nameof(encryptedText));
        var queued = (direction == WhatsAppMessageDirection.Inbound && eventType == InboundEventType)
            || (direction == WhatsAppMessageDirection.Outbound
                && eventType is EchoEventType or DeliveryFailureEventType or DeliveryDeliveredEventType or DeliveryReadEventType);
        return new WhatsAppMessage
        {
            PhoneNumberId = phoneNumberId,
            Wamid = wamid,
            EventType = eventType,
            Direction = direction,
            Kind = kind,
            Status = status,
            OccurredAtUtc = occurredAtUtc,
            ReceivedAtUtc = receivedAtUtc,
            ContactId = contactId,
            EncryptedText = encryptedText,
            EncryptedProfileName = encryptedProfileName,
            ProtectedFlowResponse = protectedFlowResponse,
            OutboxMessageId = outboxMessageId,
            OriginalUserId = originalUserId,
            OriginalMethodId = originalMethodId,
            ReplyId = replyId,
            ChannelId = channelId,
            ContentType = contentType is { Length: > 0 and <= TextLimits.ShortName } ? contentType : null,
            NextAttemptAtUtc = queued ? receivedAtUtc : null
        };
    }
    /// <summary>
    /// El motivo de un <c>status: failed</c> de un número de organización (B5): queda en la cola durable, en la misma transacción
    /// del webhook, y el procesador lo anota en el mensaje del chat y en el destinatario de la difusión dentro de su alcance.
    /// </summary>
    public static WhatsAppMessage DeliveryFailure(string phoneNumberId, string wamid, Guid outboxMessageId, Guid channelId,
        string failureReason, DateTime occurredAtUtc, DateTime receivedAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(failureReason);
        var message = Create(phoneNumberId, wamid, DeliveryFailureEventType, WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Delivery,
            WhatsAppMessageStatus.Pending, occurredAtUtc, receivedAtUtc, outboxMessageId: outboxMessageId, channelId: channelId);
        message.FailureReason = TruncateReason(failureReason);
        return message;
    }

    /// <summary>
    /// Una entrega (<c>delivered</c> o <c>read</c>) de un número de organización que la cola lleva al mensaje del chat
    /// y al destinatario de la difusión dentro de su alcance.
    /// </summary>
    public static WhatsAppMessage DeliveryStatus(string phoneNumberId, string wamid, Guid outboxMessageId, Guid channelId,
        WhatsAppMessageStatus status, DateTime occurredAtUtc, DateTime receivedAtUtc)
    {
        var eventType = status switch
        {
            WhatsAppMessageStatus.Delivered => DeliveryDeliveredEventType,
            WhatsAppMessageStatus.Read => DeliveryReadEventType,
            _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Delivery status must be Delivered or Read."),
        };
        return Create(phoneNumberId, wamid, eventType, WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Delivery,
            WhatsAppMessageStatus.Pending, occurredAtUtc, receivedAtUtc, outboxMessageId: outboxMessageId, channelId: channelId);
    }

    public bool TryLease(Guid leaseId, DateTime nowUtc, TimeSpan lifetime, int maxAttempts = 8)
    {
        if (leaseId == Guid.Empty || nowUtc.Kind != DateTimeKind.Utc || lifetime <= TimeSpan.Zero) throw new ArgumentException("Invalid lease.");
        if (!IsQueuedInbound
            || ProcessedAtUtc is not null || NextAttemptAtUtc is null || NextAttemptAtUtc > nowUtc || LeaseUntilUtc > nowUtc) return false;
        // La respuesta de un Flow tiene su propio tope, y quien la cierra avisa a lo que la esperaba: acá no se da por perdida.
        if (!IsFlowReply && !IsErasedFlowReply && Attempts >= maxAttempts) { Status = WhatsAppMessageStatus.Failed; NextAttemptAtUtc = null; LeaseId = null; LeaseUntilUtc = null; return false; }
        LeaseId = leaseId; LeaseUntilUtc = nowUtc + lifetime; Attempts++; Status = WhatsAppMessageStatus.Processing;
        return true;
    }
    public bool Complete(Guid leaseId, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (LeaseId != leaseId || LeaseUntilUtc <= nowUtc) return false;
        ProcessedAtUtc = nowUtc; LeaseId = null; LeaseUntilUtc = null; NextAttemptAtUtc = null; Status = WhatsAppMessageStatus.Processed;
        return true;
    }
    /// <summary>No se procesa ahora (por ejemplo, el módulo de la organización está apagado): se conserva sin gastar un intento.</summary>
    public bool Postpone(Guid leaseId, DateTime nowUtc, TimeSpan delay, bool technicalPause = false)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || delay <= TimeSpan.Zero) throw new ArgumentException("Invalid postponement.");
        if (LeaseId != leaseId || ProcessedAtUtc is not null) return false;
        if (technicalPause && LeaseUntilUtc > nowUtc) _deferredForPause = true;
        Attempts = Math.Max(0, Attempts - 1); Status = WhatsAppMessageStatus.Pending; LeaseId = null; LeaseUntilUtc = null;
        NextAttemptAtUtc = nowUtc + delay;
        return true;
    }
    public bool Fail(Guid leaseId, DateTime nowUtc, TimeSpan retryDelay, int maxAttempts)
    {
        if (nowUtc.Kind != DateTimeKind.Utc || retryDelay <= TimeSpan.Zero || maxAttempts < 1) throw new ArgumentException("Invalid retry.");
        if (LeaseId != leaseId || ProcessedAtUtc is not null) return false;
        Status = WhatsAppMessageStatus.Failed; LeaseId = null; LeaseUntilUtc = null;
        NextAttemptAtUtc = Attempts < maxAttempts ? nowUtc + retryDelay * Math.Min(Attempts, maxAttempts) : null;
        return true;
    }
    /// <summary>
    /// Falla técnica o devolución a la cola para otra copia de una respuesta de Flow (E14, §6.7 y §16): conserva el contador de
    /// intentos y programa el próximo intento según los intervalos del flujo, o cierra la fila cuando se agotó la ventana.
    /// </summary>
    public bool RescheduleFlowReply(Guid leaseId, DateTime nowUtc, TimeSpan? nextDelay, WhatsAppMessageStatus status)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (nextDelay is { } delay && delay <= TimeSpan.Zero) throw new ArgumentException("Invalid delay.", nameof(nextDelay));
        if (LeaseId != leaseId || ProcessedAtUtc is not null) return false;
        Status = status;
        LeaseId = null;
        LeaseUntilUtc = null;
        NextAttemptAtUtc = nextDelay is { } wait ? nowUtc + wait : null;
        return true;
    }
    public void ClearProfileName() => EncryptedProfileName = null;
    public bool ApplyDeliveryStatus(WhatsAppMessageStatus status, DateTime occurredAtUtc)
    {
        if (occurredAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.");
        if (Direction != WhatsAppMessageDirection.Outbound) return false;
        var current = DeliveryRank(Status); var next = DeliveryRank(status);
        if (next < 0 || next < current || (next == current && occurredAtUtc <= OccurredAtUtc)) return false;
        Status = status; OccurredAtUtc = occurredAtUtc;
        return true;
    }
    private static int DeliveryRank(WhatsAppMessageStatus status) => status switch
    { WhatsAppMessageStatus.Sent => 0, WhatsAppMessageStatus.Failed => 1, WhatsAppMessageStatus.Delivered => 2, WhatsAppMessageStatus.Read => 3, _ => -1 };
    /// <summary>
    /// El motivo de un <c>failed</c> crudo (el callback de entrega que se guarda tal cual llega): si Meta lo manda antes de que el
    /// outbox anote la aceptación, la aceptación lo reproduce con su motivo y no con uno genérico.
    /// </summary>
    public void RecordDeliveryFailureReason(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (Kind != WhatsAppMessageKind.Delivery || Status != WhatsAppMessageStatus.Failed)
            throw new InvalidOperationException("Only a failed delivery callback carries a failure reason.");
        FailureReason = TruncateReason(reason);
    }
    private static string TruncateReason(string reason) => reason.Length > TextLimits.ShortName ? reason[..TextLimits.ShortName] : reason;
    public void RecordMedia(string id, string? mediaType, string? sha256, string? encryptedFileName)
    {
        MediaId = id;
        MediaMimeType = mediaType;
        MediaSha256 = sha256;
        EncryptedFileName = encryptedFileName;
    }

    public void ClearMedia()
    {
        MediaId = null;
        MediaMimeType = null;
        MediaSha256 = null;
        EncryptedFileName = null;
    }

    public void ClearText()
    {
        EncryptedText = null;
        EncryptedProfileName = null;
        ProtectedFlowResponse = null;
        ClearMedia();
    }

    public void ClearPersonalData()
    {
        ClearText();
        ContactId = null;
    }
    public void MarkOutboundAccepted(DateTime nowUtc)
    {
        if (Direction != WhatsAppMessageDirection.Outbound || nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Outbound UTC required.");
        ProcessedAtUtc = nowUtc;
    }
}
