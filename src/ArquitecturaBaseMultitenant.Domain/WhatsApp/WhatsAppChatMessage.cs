using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Un mensaje de una conversación de la organización. El texto se guarda mientras exista el contacto (D4).</summary>
public sealed class WhatsAppChatMessage : WhatsAppChatMessageBase, ITenantOwned, IGrowsWithoutBound
{
    private WhatsAppChatMessage() { }
    public Guid TenantId { get; private set; }
    /// <summary>La sesión del formulario enviado o respondido en la conversación (E14, §3); <c>null</c> en los demás mensajes.</summary>
    public Guid? FlowSessionId { get; private set; }
    /// <summary>Cuenta verificada que originó la ubicación o el contacto, usada para purgar su contenido.</summary>
    public Guid? LocationAccountId { get; private set; }
    /// <summary>Clave del aviso de Formularios; nula para los demás orígenes.</summary>
    public Guid? FormActionNoticeId { get; private set; }
    public WhatsAppFormNoticeKind? FormNoticeKind { get; private set; }
    public string? FormNoticeName { get; private set; }
    public string? SharedContactData { get; private set; }
    public string? Transcript { get; private set; }
    public bool? TranscriptionFailed { get; private set; }

    /// <summary>
    /// Un audio que espera su transcripción o un aviso de una acción que espera su copia a la conversación vinculada es un ítem
    /// del turno de su organización (ADR 0080): <see cref="Attempts"/> cuenta los intentos fallidos y
    /// <see cref="NextAttemptAtUtc"/> dice cuándo vence; nula en los demás mensajes y en los ya atendidos.
    /// </summary>
    public int Attempts { get; private set; }

    public DateTime? NextAttemptAtUtc { get; private set; }

    private bool IsTranscriptionCandidate => Kind == WhatsAppChatMessageKind.Media && MediaKind == WhatsAppMediaKind.Audio
        && Direction == WhatsAppMessageDirection.Inbound;

    /// <summary>Deja el audio entrante esperando su transcripción desde <paramref name="nowUtc"/>.</summary>
    public bool AwaitTranscription(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (!IsTranscriptionCandidate || Transcript is not null || TranscriptionFailed is true) return false;
        NextAttemptAtUtc ??= nowUtc;
        return true;
    }

    /// <summary>Deja el aviso de una acción esperando su copia a la conversación vinculada desde <paramref name="nowUtc"/>.</summary>
    public bool AwaitNoticeCopy(DateTime nowUtc)
    {
        RequireUtc(nowUtc);
        if (FormActionNoticeId is null || LocationAccountId is not null) return false;
        NextAttemptAtUtc ??= nowUtc;
        return true;
    }

    /// <summary>Lo reserva para el turno que lo procesa: no vuelve a vencer hasta <paramref name="untilUtc"/>.</summary>
    public void ClaimTurnItem(DateTime untilUtc)
    {
        RequireUtc(untilUtc);
        if (NextAttemptAtUtc is null) throw new InvalidOperationException("The chat message is not awaiting its turn.");
        NextAttemptAtUtc = untilUtc;
    }

    /// <summary>Anota un intento fallido y la próxima vez que vence.</summary>
    public void ScheduleTurnRetry(DateTime nextAttemptAtUtc)
    {
        RequireUtc(nextAttemptAtUtc);
        if (NextAttemptAtUtc is null) return;
        Attempts++;
        NextAttemptAtUtc = nextAttemptAtUtc;
    }

    /// <summary>El ítem quedó atendido, en cualquier estado final: deja de vencer para el turno.</summary>
    public void CompleteTurnItem() => NextAttemptAtUtc = null;

    private static void RequireUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC required.", nameof(value));
    }

    public bool RecordTranscription(string? text)
    {
        if (Kind != WhatsAppChatMessageKind.Media || MediaKind != WhatsAppMediaKind.Audio ||
            Direction != WhatsAppMessageDirection.Inbound || Transcript is not null || TranscriptionFailed is true)
            return false;
        var normalized = text?.Trim();
        Transcript = string.IsNullOrWhiteSpace(normalized) ? null :
            normalized.Length <= WhatsAppTextLimits.MessageText ? normalized : normalized[..WhatsAppTextLimits.MessageText];
        TranscriptionFailed = Transcript is null ? true : null;
        return true;
    }

    public override void ClearContent()
    {
        base.ClearContent();
        SharedContactData = null;
        Transcript = null;
        TranscriptionFailed = null;
    }

    public static WhatsAppChatMessage Inbound(Guid chatId, string wamid, string? text, WhatsAppMediaKind? mediaKind, DateTime occurredAtUtc)
    {
        var message = new WhatsAppChatMessage();
        message.InitializeInbound(chatId, wamid, text, mediaKind, occurredAtUtc);
        return message;
    }

    public static WhatsAppChatMessage InboundSharedContact(Guid chatId, string wamid, string contactData, DateTime occurredAtUtc,
        Guid? sourceAccountId)
    {
        var message = new WhatsAppChatMessage { SharedContactData = contactData, LocationAccountId = sourceAccountId };
        message.InitializeInbound(chatId, wamid, text: null, WhatsAppMediaKind.Other, occurredAtUtc);
        return message;
    }

    public static WhatsAppChatMessage InboundForm(Guid chatId, string wamid, Guid? flowSessionId, DateTime occurredAtUtc)
    {
        if (flowSessionId == Guid.Empty) throw new ArgumentException("FlowSessionId cannot be empty.", nameof(flowSessionId));
        var message = new WhatsAppChatMessage { FlowSessionId = flowSessionId };
        message.InitializeInboundForm(chatId, wamid, occurredAtUtc);
        return message;
    }

    /// <summary>Un punto o la omisión de la ubicación, con su sesión si resolvió un pedido.</summary>
    public static WhatsAppChatMessage InboundLocation(Guid chatId, string wamid, Guid? sessionId, string? point, DateTime occurredAtUtc,
        Guid? locationAccountId = null)
    {
        var message = new WhatsAppChatMessage { FlowSessionId = sessionId, LocationAccountId = point is null ? null : locationAccountId };
        message.InitializeInboundEvent(chatId, wamid, point is null ? WhatsAppChatMessageKind.Event : WhatsAppChatMessageKind.Location,
            point, occurredAtUtc);
        return message;
    }

    public void ClearRetainedContent()
    {
        ClearContent();
        LocationAccountId = null;
        FormNoticeName = null;
    }

    public static WhatsAppChatMessage FromPhone(Guid chatId, string wamid, string? text, WhatsAppMediaKind? mediaKind, DateTime occurredAtUtc)
    {
        var message = new WhatsAppChatMessage();
        message.InitializeFromPhone(chatId, wamid, text, mediaKind, occurredAtUtc);
        return message;
    }

    public static WhatsAppChatMessage Outbound(Guid chatId, WhatsAppChatMessageKind kind, Guid? authorUserId, string? authorName, string text,
        Guid outboxMessageId, Guid? templateId, DateTime nowUtc)
    {
        var message = new WhatsAppChatMessage();
        message.InitializeOutbound(chatId, kind, authorUserId, authorName, text, outboxMessageId, templateId, nowUtc);
        return message;
    }

    public static WhatsAppChatMessage FormActionNotice(Guid chatId, Guid noticeId, string text, Guid outboxMessageId,
        Guid? templateId, bool hasDocument, Guid? locationAccountId, DateTime nowUtc, string? formName, bool stalled)
    {
        if (noticeId == Guid.Empty) throw new ArgumentException("An action notice is required.", nameof(noticeId));
        var message = new WhatsAppChatMessage
        {
            FormActionNoticeId = noticeId,
            LocationAccountId = locationAccountId,
            FormNoticeKind = stalled ? WhatsAppFormNoticeKind.Stalled : WhatsAppFormNoticeKind.Rule,
            FormNoticeName = formName,
        };
        if (hasDocument && templateId is null)
            message.InitializeOutboundMedia(chatId, null, null, text, WhatsAppMediaKind.Document, outboxMessageId, nowUtc);
        else
            message.InitializeOutbound(chatId, templateId is null ? WhatsAppChatMessageKind.Text : WhatsAppChatMessageKind.Template,
                null, null, text, outboxMessageId, templateId, nowUtc);
        return message;
    }

    public static WhatsAppChatMessage OutboundForm(Guid chatId, Guid? authorUserId, string? authorName, string text,
        Guid outboxMessageId, Guid flowSessionId, DateTime nowUtc, bool locationRequest = false)
    {
        if (authorUserId == Guid.Empty) throw new ArgumentException("An author is required.", nameof(authorUserId));
        if (flowSessionId == Guid.Empty) throw new ArgumentException("A flow session is required.", nameof(flowSessionId));
        var message = new WhatsAppChatMessage { FlowSessionId = flowSessionId };
        var kind = locationRequest ? WhatsAppChatMessageKind.LocationRequest : WhatsAppChatMessageKind.Form;
        message.InitializeOutbound(chatId, kind, authorUserId, authorName, text, outboxMessageId, null, nowUtc);
        return message;
    }

    public static WhatsAppChatMessage OutboundMedia(Guid chatId, Guid authorUserId, string? authorName, string? caption,
        WhatsAppMediaKind mediaKind, Guid outboxMessageId, DateTime nowUtc)
    {
        var message = new WhatsAppChatMessage();
        message.InitializeOutboundMedia(chatId, authorUserId, authorName, caption, mediaKind, outboxMessageId, nowUtc);
        return message;
    }

    public static WhatsAppChatMessage Note(Guid chatId, Guid authorUserId, string? authorName, string text, DateTime nowUtc)
    {
        var message = new WhatsAppChatMessage();
        message.InitializeNote(chatId, authorUserId, authorName, text, nowUtc);
        return message;
    }
}

public enum WhatsAppFormNoticeKind { Rule, Stalled }
