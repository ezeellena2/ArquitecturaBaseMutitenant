using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>
/// Un mensaje de una conversación de atención: de la otra parte, una respuesta, una plantilla, una nota interna (que nunca
/// sale a Meta) o un evento. Los archivos se informan por su tipo, sin descarga, hasta la E14 (D7).
/// </summary>
public abstract class WhatsAppChatMessageBase : Entity
{
    public Guid ChatId { get; private set; }
    public WhatsAppChatMessageKind Kind { get; private set; }
    public WhatsAppMessageDirection Direction { get; private set; }
    public Guid? AuthorUserId { get; private set; }
    /// <summary>El nombre de quien escribió, copiado al escribir: la conversación no cambia si la persona se va.</summary>
    public string? AuthorName { get; private set; }
    public string? Text { get; private set; }
    public WhatsAppMediaKind? MediaKind { get; private set; }
    public WhatsAppChatMessageStatus Status { get; private set; }
    public string? FailureReason { get; private set; }
    /// <summary>El identificador de Meta: en la entrada deduplica, en la salida une los estados de entrega.</summary>
    public string? Wamid { get; private set; }
    public Guid? OutboxMessageId { get; private set; }
    public Guid? TemplateId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    /// <summary>
    /// Quién marcó como revisado un envío «Sin confirmar» (ADR 0066 §2) y cuándo; el nombre se copia al revisar, como el del
    /// autor. Revisar no reenvía ni dice que llegó.
    /// </summary>
    public Guid? ReviewedByUserId { get; private set; }
    public string? ReviewedByName { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }
    /// <summary>
    /// true en un mensaje saliente que la organización mandó desde la app WhatsApp Business del celular, en coexistencia
    /// (B10); false en los demás.
    /// </summary>
    public bool SentFromPhone { get; private set; }

    protected void InitializeInbound(Guid chatId, string wamid, string? text, WhatsAppMediaKind? mediaKind, DateTime occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        Initialize(chatId, text is null && mediaKind is null ? WhatsAppChatMessageKind.Event : mediaKind is null ? WhatsAppChatMessageKind.Text : WhatsAppChatMessageKind.Media,
            WhatsAppMessageDirection.Inbound, null, null, text, occurredAtUtc);
        Wamid = wamid; MediaKind = mediaKind; Status = WhatsAppChatMessageStatus.Received;
    }

    protected void InitializeInboundForm(Guid chatId, string wamid, DateTime occurredAtUtc) =>
        InitializeInboundEvent(chatId, wamid, WhatsAppChatMessageKind.Form, null, occurredAtUtc);

    protected void InitializeInboundEvent(Guid chatId, string wamid, WhatsAppChatMessageKind kind, string? text, DateTime occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        Initialize(chatId, kind, WhatsAppMessageDirection.Inbound, null, null, text, occurredAtUtc);
        Wamid = wamid;
        Status = WhatsAppChatMessageStatus.Received;
    }

    /// <summary>
    /// Una respuesta enviada desde la app del celular en coexistencia (B10): saliente, sin autor, sin pasar por el outbox,
    /// ya enviada y deduplicada por su identificador de Meta.
    /// </summary>
    protected void InitializeFromPhone(Guid chatId, string wamid, string? text, WhatsAppMediaKind? mediaKind, DateTime occurredAtUtc)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wamid);
        Initialize(chatId, text is null && mediaKind is null ? WhatsAppChatMessageKind.Event : mediaKind is null ? WhatsAppChatMessageKind.Text : WhatsAppChatMessageKind.Media,
            WhatsAppMessageDirection.Outbound, null, null, text, occurredAtUtc);
        Wamid = wamid; MediaKind = mediaKind; Status = WhatsAppChatMessageStatus.Sent; SentFromPhone = true;
    }

    protected void InitializeOutbound(Guid chatId, WhatsAppChatMessageKind kind, Guid? authorUserId, string? authorName, string text,
        Guid outboxMessageId, Guid? templateId, DateTime nowUtc)
    {
        if (kind is not (WhatsAppChatMessageKind.Text or WhatsAppChatMessageKind.Template or WhatsAppChatMessageKind.Form or WhatsAppChatMessageKind.LocationRequest))
            throw new ArgumentOutOfRangeException(nameof(kind));
        if (outboxMessageId == Guid.Empty) throw new ArgumentException("The outbox message is required.", nameof(outboxMessageId));
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Initialize(chatId, kind, WhatsAppMessageDirection.Outbound, authorUserId, authorName, text, nowUtc);
        OutboxMessageId = outboxMessageId; TemplateId = templateId; Status = WhatsAppChatMessageStatus.Pending;
    }

    protected void InitializeOutboundMedia(Guid chatId, Guid? authorUserId, string? authorName, string? caption,
        WhatsAppMediaKind mediaKind, Guid outboxMessageId, DateTime nowUtc)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(authorUserId, Guid.Empty);
        ArgumentOutOfRangeException.ThrowIfEqual(outboxMessageId, Guid.Empty);
        Initialize(chatId, WhatsAppChatMessageKind.Media, WhatsAppMessageDirection.Outbound, authorUserId, authorName, caption, nowUtc);
        MediaKind = mediaKind;
        OutboxMessageId = outboxMessageId;
        Status = WhatsAppChatMessageStatus.Pending;
    }

    protected void InitializeNote(Guid chatId, Guid authorUserId, string? authorName, string text, DateTime nowUtc)
    {
        if (authorUserId == Guid.Empty) throw new ArgumentException("An author is required.", nameof(authorUserId));
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        Initialize(chatId, WhatsAppChatMessageKind.Note, WhatsAppMessageDirection.Outbound, authorUserId, authorName, text, nowUtc);
        Status = WhatsAppChatMessageStatus.Sent;
    }

    /// <summary>Lo que Meta informa del envío; nunca vuelve atrás (entregado no pasa a enviado ni fallo pisa entregado).</summary>
    public bool ApplyDelivery(WhatsAppChatMessageStatus status, string? wamid, string? failureReason)
    {
        if (Direction != WhatsAppMessageDirection.Outbound || Kind == WhatsAppChatMessageKind.Note) return false;
        if (status is WhatsAppChatMessageStatus.Pending or WhatsAppChatMessageStatus.Uncertain) return false;
        if (wamid is not null) Wamid ??= wamid;
        if (Status == WhatsAppChatMessageStatus.Failed && status == WhatsAppChatMessageStatus.Sent) return false;
        if (Status == WhatsAppChatMessageStatus.Failed && status == WhatsAppChatMessageStatus.Failed)
        {
            if (FailureReason is not null || string.IsNullOrWhiteSpace(failureReason)) return false;
            FailureReason = failureReason;
            return true;
        }
        if (Rank(status) <= Rank(Status) && status != WhatsAppChatMessageStatus.Failed) return false;
        if (status == WhatsAppChatMessageStatus.Failed && Rank(Status) >= Rank(WhatsAppChatMessageStatus.Delivered)) return false;
        Status = status;
        FailureReason = status == WhatsAppChatMessageStatus.Failed ? failureReason : null;
        return true;
    }

    /// <summary>
    /// Consolida sobre la fila del chat el último estado conocido desde el outbox y sus eventos de entrega antes de purgarlos.
    /// Permite pasar de <see cref="WhatsAppChatMessageStatus.Pending"/> a <see cref="WhatsAppChatMessageStatus.Uncertain"/>
    /// para conservar la revisión manual cuando la cola ya no esté.
    /// </summary>
    public bool ConsolidateOutbox(WhatsAppChatMessageStatus status, string? wamid, string? failureReason)
    {
        if (Direction != WhatsAppMessageDirection.Outbound || Kind == WhatsAppChatMessageKind.Note) return false;
        if (wamid is not null) Wamid ??= wamid;
        if (status == WhatsAppChatMessageStatus.Pending) return false;
        if (status == WhatsAppChatMessageStatus.Uncertain)
        {
            if (Status != WhatsAppChatMessageStatus.Pending) return false;
            Status = WhatsAppChatMessageStatus.Uncertain;
            FailureReason = failureReason;
            return true;
        }
        return ApplyDelivery(status, wamid: null, failureReason);
    }

    /// <summary>Borra el texto y el autor (retención y bajas); el mensaje queda como hecho sin contenido.</summary>
    public virtual void ClearContent() { Text = null; AuthorName = null; }

    /// <summary>Quita del audio el texto que ya tiene su propio mensaje y estado de entrega.</summary>
    public string? TakeAudioCaption()
    {
        if (Direction != WhatsAppMessageDirection.Outbound || MediaKind != WhatsAppMediaKind.Audio || OutboxMessageId is null)
            return null;

        var caption = Text;
        Text = null;
        return caption;
    }

    /// <summary>
    /// Marca como revisado un envío que quedó «Sin confirmar»: quien decide si lo manda de nuevo. Solo lo que salió (no una
    /// nota ni lo recibido); la primera revisión queda y otra no la cambia (devuelve false).
    /// </summary>
    public bool MarkReviewed(Guid userId, string? name, DateTime nowUtc)
    {
        if (userId == Guid.Empty) throw new ArgumentException("A reviewer is required.", nameof(userId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(nowUtc));
        if (Direction != WhatsAppMessageDirection.Outbound || Kind == WhatsAppChatMessageKind.Note || OutboxMessageId is null)
            throw new InvalidOperationException("Only a sent message can be reviewed.");
        if (ReviewedAtUtc is not null) return false;
        if (name?.Length > TextLimits.PersonDisplayName) name = name[..TextLimits.PersonDisplayName];
        ReviewedByUserId = userId; ReviewedByName = name; ReviewedAtUtc = nowUtc;
        return true;
    }

    /// <summary>
    /// La cuenta se eliminó: el mensaje o la nota que escribió quedan sin su nombre, y la revisión que hizo, sin quién (queda
    /// cuándo).
    /// </summary>
    public void ForgetAuthor(Guid userId)
    {
        if (AuthorUserId == userId) { AuthorUserId = null; AuthorName = null; }
        if (ReviewedByUserId == userId) { ReviewedByUserId = null; ReviewedByName = null; }
    }

    private void Initialize(Guid chatId, WhatsAppChatMessageKind kind, WhatsAppMessageDirection direction, Guid? authorUserId, string? authorName,
        string? text, DateTime createdAtUtc)
    {
        if (chatId == Guid.Empty) throw new ArgumentException("A chat is required.", nameof(chatId));
        if (createdAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(createdAtUtc));
        if (text?.Length > WhatsAppTextLimits.MessageText) throw new ArgumentException("The text is too long.", nameof(text));
        if (authorName?.Length > TextLimits.PersonDisplayName) authorName = authorName[..TextLimits.PersonDisplayName];
        ChatId = chatId; Kind = kind; Direction = direction; AuthorUserId = authorUserId; AuthorName = authorName; Text = text;
        CreatedAtUtc = createdAtUtc;
    }

    private static int Rank(WhatsAppChatMessageStatus status) => status switch
    {
        WhatsAppChatMessageStatus.Pending => 0,
        WhatsAppChatMessageStatus.Failed => 1,
        WhatsAppChatMessageStatus.Sent => 2,
        WhatsAppChatMessageStatus.Delivered => 3,
        WhatsAppChatMessageStatus.Read => 4,
        _ => -1,
    };
}
