using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.WhatsApp;

/// <summary>Estado durable de una sesión de formulario enviada por WhatsApp (E14, §3 y §6.6).</summary>
public enum WhatsAppFlowSessionState
{
    Pending,
    Completed,
    Rejected,
    Expired,
    Receiving,
}

public enum WhatsAppFlowLocationState { Requested, Received, Skipped }

/// <summary>
/// Sesión durable de un formulario enviado desde una conversación de WhatsApp de la organización (E14, §3, §6.6 y 270).
/// El <c>flow_token</c> viaja solo hacia Meta; acá se guarda únicamente su SHA-256 (<see cref="TokenHash"/>).
/// <see cref="ExpiresAtUtc"/> se fija al mandar con <c>Effective(FlowSessionHours)</c>, así bajar el máximo después no acorta
/// una sesión ya emitida. <see cref="ProtectedOffer"/> guarda la oferta dinámica cifrada con <c>IPayloadProtector</c> (T19).
/// </summary>
public sealed class WhatsAppFlowSession : Entity, ITenantOwned
{
    private WhatsAppFlowSession() { }

    public Guid TenantId { get; private set; }
    public Guid ConversationId { get; private set; }
    public WhatsAppInbox Inbox { get; private set; }
    public Guid? RecipientUserId { get; private set; }
    public Guid? RecipientContactId { get; private set; }
    public Guid? SentByUserId { get; private set; }
    public bool SentByAssistant { get; private set; }
    public Guid? SentByAgentId { get; private set; }
    public Guid? SuggestedByRecordId { get; private set; }
    public Guid VersionId { get; private set; }
    public int VersionNumber { get; private set; }
    public Guid BindingId { get; private set; }
    public string FormName { get; private set; } = string.Empty;
    public string Culture { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTime SentAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }
    public WhatsAppFlowSessionState State { get; private set; }
    public Guid? RecordId { get; private set; }
    public string? RecordNumber { get; private set; }
    public string? ErrorCode { get; private set; }
    public string? ErrorFieldLabel { get; private set; }
    public Guid? ResponseMessageId { get; private set; }
    public Guid? ReplacedBySessionId { get; private set; }
    public int? ExpectedFileCount { get; private set; }
    public string? ProtectedOffer { get; private set; }
    public string? ProtectedPrefill { get; private set; }
    public Guid? SourceRef { get; private set; }
    public Guid? SourceAttachmentFieldId { get; private set; }
    public string? OfferHash { get; private set; }
    public WhatsAppFlowLocationState? LocationState { get; private set; }
    public string? ProtectedLocation { get; private set; }
    /// <summary>Cuenta que envió el punto cifrado, conservada hasta que el punto se purga.</summary>
    public Guid? LocationAccountId { get; private set; }

    public static WhatsAppFlowSession CreateForMember(
        Guid conversationId,
        Guid recipientUserId,
        Guid? sentByUserId,
        Guid versionId,
        int versionNumber,
        Guid bindingId,
        string formName,
        string culture,
        string tokenHash,
        DateTime sentAtUtc,
        DateTime expiresAtUtc,
        string? protectedOffer,
        string? offerHash)
    {
        if (recipientUserId == Guid.Empty) throw new ArgumentException("A recipient user is required.", nameof(recipientUserId));
        return CreateCore(WhatsAppInbox.Internal, conversationId, recipientUserId, null, sentByUserId, versionId, versionNumber,
            bindingId, formName, culture, tokenHash, sentAtUtc, expiresAtUtc, protectedOffer, offerHash);
    }

    public static WhatsAppFlowSession CreateForCustomer(
        Guid conversationId,
        Guid recipientContactId,
        Guid? sentByUserId,
        Guid versionId,
        int versionNumber,
        Guid bindingId,
        string formName,
        string culture,
        string tokenHash,
        DateTime sentAtUtc,
        DateTime expiresAtUtc,
        string? protectedOffer,
        string? offerHash)
    {
        if (recipientContactId == Guid.Empty) throw new ArgumentException("A recipient contact is required.", nameof(recipientContactId));
        return CreateCore(WhatsAppInbox.Customers, conversationId, null, recipientContactId, sentByUserId, versionId, versionNumber,
            bindingId, formName, culture, tokenHash, sentAtUtc, expiresAtUtc, protectedOffer, offerHash);
    }

    /// <summary>Registra un único reenvío. El formulario original todavía admite una respuesta tardía dentro de su plazo.</summary>
    public void MarkReplacedBy(Guid replacementId)
    {
        if (replacementId == Guid.Empty || replacementId == Id)
            throw new ArgumentException("A distinct replacement session is required.", nameof(replacementId));
        if (State != WhatsAppFlowSessionState.Pending || ResponseMessageId is not null || ReplacedBySessionId is not null)
            throw new InvalidOperationException("Only an open send without a reply or replacement can be resent.");
        ReplacedBySessionId = replacementId;
    }

    public void SupersedeAfterChatPrefill(Guid replacementId)
    {
        MarkReplacedBy(replacementId);
        State = WhatsAppFlowSessionState.Expired;
        ClearOffer();
    }

    /// <summary>La cuenta se eliminó (B11): olvida su usuario en quién envió y en quién recibió, sin perder la sesión.</summary>
    public void ForgetUser(Guid userId)
    {
        if (LocationAccountId == userId || RecipientUserId == userId) ProtectedPrefill = null;
        if (LocationAccountId == userId || (LocationAccountId is null && RecipientUserId == userId))
        {
            ProtectedLocation = null;
            LocationAccountId = null;
        }
        if (RecipientUserId == userId)
            RecipientUserId = null;
        if (SentByUserId == userId) SentByUserId = null;
    }

    /// <summary>Limpia la oferta cifrada cuando la sesión ya se procesó o venció (§6.9).</summary>
    public void ClearOffer()
    {
        ProtectedOffer = null;
        ProtectedLocation = null;
        // Si la ubicación identificó a la persona, se conserva el vínculo para su baja mientras quede prellenado cifrado.
        if (ProtectedPrefill is null) LocationAccountId = null;
    }

    public void SetProtectedPrefill(string protectedPrefill)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedPrefill);
        if (ProtectedPrefill is not null) throw new InvalidOperationException("The prefill is already sealed.");
        ProtectedPrefill = protectedPrefill;
    }

    public void SealSourceDocument(Guid documentId, Guid? attachmentFieldId)
    {
        if (documentId == Guid.Empty) throw new ArgumentException("A source document is required.", nameof(documentId));
        if (attachmentFieldId == Guid.Empty) throw new ArgumentException("An attachment field ID must be valid.", nameof(attachmentFieldId));
        if (SourceRef is not null || State != WhatsAppFlowSessionState.Pending)
            throw new InvalidOperationException("Only a new flow can seal its source document.");
        SourceRef = documentId;
        SourceAttachmentFieldId = attachmentFieldId;
    }

    public void SealSuggestionSource(Guid recordId)
    {
        if (recordId == Guid.Empty) throw new ArgumentException("A source record is required.", nameof(recordId));
        if (SuggestedByRecordId is not null) throw new InvalidOperationException("The suggestion source is already sealed.");
        SuggestedByRecordId = recordId;
    }

    public void RequestLocation(string protectedPendingFlow)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(protectedPendingFlow);
        if (LocationState is not null || State != WhatsAppFlowSessionState.Pending)
            throw new InvalidOperationException("Only a new pending flow can request a location.");
        LocationState = WhatsAppFlowLocationState.Requested;
        ProtectedLocation = protectedPendingFlow;
    }

    public bool CanResolveLocation(DateTime occurredAtUtc, DateTime nowUtc) => LocationState == WhatsAppFlowLocationState.Requested
        && State == WhatsAppFlowSessionState.Pending && ProtectedLocation is not null && ReplacedBySessionId is null
        && ResponseMessageId is null && SentAtUtc <= occurredAtUtc && occurredAtUtc <= ExpiresAtUtc && nowUtc < ExpiresAtUtc;

    public void ResolveLocation(string? protectedPoint, Guid? locationAccountId = null)
    {
        if (LocationState != WhatsAppFlowLocationState.Requested || State != WhatsAppFlowSessionState.Pending)
            throw new InvalidOperationException("The flow is not waiting for a location.");
        ProtectedLocation = protectedPoint;
        LocationAccountId = protectedPoint is null ? null : locationAccountId;
        LocationState = protectedPoint is null ? WhatsAppFlowLocationState.Skipped : WhatsAppFlowLocationState.Received;
    }

    public void SealReplacementLocation(string? protectedPoint, Guid? locationAccountId)
    {
        if (LocationState is not null || State != WhatsAppFlowSessionState.Pending)
            throw new InvalidOperationException("Only a new pending flow can seal its previous location decision.");
        LocationState = protectedPoint is null ? WhatsAppFlowLocationState.Skipped : WhatsAppFlowLocationState.Received;
        ProtectedLocation = protectedPoint;
        LocationAccountId = protectedPoint is null ? null : locationAccountId;
    }

    public void AttributeChatPrefillToAccount(Guid accountId)
    {
        if (accountId == Guid.Empty || ProtectedPrefill is null || State != WhatsAppFlowSessionState.Pending
            || LocationAccountId is { } current && current != accountId)
            throw new InvalidOperationException("The sealed prefill must belong to the same account as the current location.");
        LocationAccountId = accountId;
    }

    /// <summary>Asocia el mensaje entrante mientras la respuesta se valida y captura en Forms (<c>Saving</c>, §6.7).</summary>
    public void AttachResponse(Guid responseMessageId)
    {
        if (responseMessageId == Guid.Empty) throw new ArgumentException("A response message id is required.", nameof(responseMessageId));
        if (ResponseMessageId is { } current && current != responseMessageId)
            throw new InvalidOperationException("The session is already bound to another response message.");
        ResponseMessageId = responseMessageId;
    }

    /// <summary>Conserva la oferta hasta que termine la captura y anuncia cuántos archivos se están bajando.</summary>
    public void BeginReceiving(Guid responseMessageId, int expectedFileCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(expectedFileCount, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(expectedFileCount, StructuredRecordFileLimits.Count);
        if (State is not (WhatsAppFlowSessionState.Pending or WhatsAppFlowSessionState.Receiving)
            || ExpectedFileCount is { } existing && existing != expectedFileCount)
            throw new InvalidOperationException("The session cannot receive these files.");

        AttachResponse(responseMessageId);
        State = WhatsAppFlowSessionState.Receiving;
        ExpectedFileCount = expectedFileCount;
    }

    /// <summary>Marca la sesión como completada con el comprobante emitido por Forms y purga la oferta (E14, §6.7 y T19).</summary>
    public void Complete(Guid responseMessageId, Guid recordId, string recordNumber)
    {
        AttachResponse(responseMessageId);
        if (recordId == Guid.Empty) throw new ArgumentException("A record id is required.", nameof(recordId));
        ArgumentException.ThrowIfNullOrWhiteSpace(recordNumber);
        var trimmed = recordNumber.Trim();
        if (trimmed.Length > TextLimits.ShortName)
            throw new ArgumentException("RecordNumber exceeds maximum length.", nameof(recordNumber));

        State = WhatsAppFlowSessionState.Completed;
        ExpectedFileCount = null;
        RecordId = recordId;
        RecordNumber = trimmed;
        ErrorCode = null;
        ErrorFieldLabel = null;
        ClearOffer();
    }

    /// <summary>El envío perdió autorización antes de salir. Cierra la oferta sin simular una respuesta de la persona.</summary>
    public void RejectDispatch()
    {
        if (State != WhatsAppFlowSessionState.Pending || ResponseMessageId is not null || ReplacedBySessionId is not null)
            throw new InvalidOperationException("Only an unanswered pending session can be rejected before dispatch.");
        State = WhatsAppFlowSessionState.Rejected;
        ErrorCode = WhatsAppSendFailures.NotAllowed;
        ProtectedPrefill = null;
        ClearOffer();
    }

    /// <summary>Marca la sesión como rechazada con su código y la etiqueta de la pregunta si aplica, y purga la oferta (§6.7 y O30).</summary>
    public void Reject(Guid responseMessageId, string errorCode, string? errorFieldLabel = null)
    {
        AttachResponse(responseMessageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        State = WhatsAppFlowSessionState.Rejected;
        ExpectedFileCount = null;
        RecordId = null;
        RecordNumber = null;
        ErrorCode = NormalizeErrorCode(errorCode);
        ErrorFieldLabel = NormalizeFieldLabel(errorFieldLabel);
        ClearOffer();
    }

    /// <summary>Marca la sesión como vencida cuando la hora firmada de Meta supera <see cref="ExpiresAtUtc"/> (§6.7 y §14).</summary>
    public void MarkExpired(Guid responseMessageId, string errorCode)
    {
        AttachResponse(responseMessageId);
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        State = WhatsAppFlowSessionState.Expired;
        ExpectedFileCount = null;
        RecordId = null;
        RecordNumber = null;
        ErrorCode = NormalizeErrorCode(errorCode);
        ErrorFieldLabel = null;
        ClearOffer();
    }

    public override string ToString() => nameof(WhatsAppFlowSession);

    public void AttributeToAssistant(Guid agentId)
    {
        if (!SentByAssistant || SentByAgentId is not null || agentId == Guid.Empty)
            throw new InvalidOperationException("Only an unattributed assistant session can be attributed.");
        SentByAgentId = agentId;
    }

    private static string NormalizeErrorCode(string errorCode)
    {
        var trimmed = errorCode.Trim();
        return trimmed.Length <= WhatsAppFlowLimits.ErrorCode ? trimmed : trimmed[..WhatsAppFlowLimits.ErrorCode];
    }

    private static string? NormalizeFieldLabel(string? label)
    {
        if (string.IsNullOrWhiteSpace(label)) return null;
        var trimmed = label.Trim();
        return trimmed.Length <= TextLimits.PersonName ? trimmed : trimmed[..TextLimits.PersonName];
    }

    private static WhatsAppFlowSession CreateCore(
        WhatsAppInbox inbox,
        Guid conversationId,
        Guid? recipientUserId,
        Guid? recipientContactId,
        Guid? sentByUserId,
        Guid versionId,
        int versionNumber,
        Guid bindingId,
        string formName,
        string culture,
        string tokenHash,
        DateTime sentAtUtc,
        DateTime expiresAtUtc,
        string? protectedOffer,
        string? offerHash)
    {
        if (conversationId == Guid.Empty) throw new ArgumentException("A conversation is required.", nameof(conversationId));
        if (sentByUserId == Guid.Empty) throw new ArgumentException("A sender user is required.", nameof(sentByUserId));
        if (versionId == Guid.Empty) throw new ArgumentException("A version is required.", nameof(versionId));
        ArgumentOutOfRangeException.ThrowIfLessThan(versionNumber, 1);
        if (bindingId == Guid.Empty) throw new ArgumentException("A flow binding is required.", nameof(bindingId));
        ArgumentException.ThrowIfNullOrWhiteSpace(formName);
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentException.ThrowIfNullOrWhiteSpace(tokenHash);
        if (sentAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(sentAtUtc));
        if (expiresAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(expiresAtUtc));
        if (expiresAtUtc <= sentAtUtc) throw new ArgumentException("Expiration must be after sent instant.", nameof(expiresAtUtc));

        var trimmedName = formName.Trim();
        var trimmedCulture = culture.Trim();
        var trimmedHash = tokenHash.Trim();
        if (trimmedName.Length > WhatsAppFlowLimits.ScreenTitle)
            throw new ArgumentException("FormName exceeds maximum length.", nameof(formName));
        if (trimmedCulture.Length > TextLimits.ShortName)
            throw new ArgumentException("Culture exceeds maximum length.", nameof(culture));
        if (trimmedHash.Length != WhatsAppFlowLimits.ContentHashLength)
            throw new ArgumentException("TokenHash must be a 64-char SHA-256 hex digest.", nameof(tokenHash));
        if ((protectedOffer is null) != (offerHash is null))
            throw new ArgumentException("ProtectedOffer and OfferHash must both be null or both be populated.");
        if (offerHash is not null && offerHash.Trim().Length != WhatsAppFlowLimits.ContentHashLength)
            throw new ArgumentException("OfferHash must be a 64-char SHA-256 hex digest.", nameof(offerHash));

        return new WhatsAppFlowSession
        {
            ConversationId = conversationId,
            Inbox = inbox,
            RecipientUserId = recipientUserId,
            RecipientContactId = recipientContactId,
            SentByUserId = sentByUserId,
            SentByAssistant = sentByUserId is null,
            VersionId = versionId,
            VersionNumber = versionNumber,
            BindingId = bindingId,
            FormName = trimmedName,
            Culture = trimmedCulture,
            TokenHash = trimmedHash,
            SentAtUtc = sentAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            State = WhatsAppFlowSessionState.Pending,
            ProtectedOffer = protectedOffer,
            OfferHash = offerHash?.Trim(),
        };
    }
}
