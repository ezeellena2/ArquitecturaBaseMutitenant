using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public enum FormDocumentState { Received, Proposed, Unclassified, Confirmed, AutoLoaded, Discarded }

public enum FormDocumentUnreadReason { Protected, DailyLimit, TooManyPages, RereadLimit, Unreadable }

public enum FormDocumentDiscardReason { Manual, Expired }

public enum FormDocumentInbox { Customers, Internal }

/// <summary>Documento privado de la organización. El archivo original y su nombre pertenecen a StoredFiles.</summary>
public sealed partial class FormDocument : Entity, ITenantOwned, IVersioned, IGrowsWithoutBound
{
    public const string FileUse = "forms:document";

    private FormDocument() { }

    public Guid TenantId { get; private set; }
    public uint Version { get; private set; }
    public Guid FileId { get; private set; }
    public Guid SourceMessageId { get; private set; }
    public Guid ConversationId { get; private set; }
    public Guid? CompanyId { get; private set; }
    public FormDocumentInbox Inbox { get; private set; }
    public Guid? SenderUserId { get; private set; }
    public Guid? SenderContactId { get; private set; }
    public int? SourceRow { get; private set; }
    public DateTime ReceivedAtUtc { get; private set; }
    public DateTime LastChangedAtUtc { get; private set; }
    public FormDocumentState State { get; private set; }
    public FormDocumentUnreadReason? UnreadReason { get; private set; }
    public FormDocumentDiscardReason? DiscardReason { get; private set; }
    public DateTime? ExpiresAtUtc { get; private set; }
    public DateTime? DeleteAtUtc { get; private set; }
    public Guid? DefinitionId { get; private set; }
    public Guid? VersionId { get; private set; }
    public Guid[]? CandidateDefinitionIds { get; private set; }
    public Guid[]? ReadFieldIds { get; private set; }

    public void RecordReadFields(IEnumerable<Guid> fields)
    {
        if (State != FormDocumentState.Confirmed || ReviewedByUserId is null)
            throw new InvalidOperationException("A human review must be confirmed before recording reading precision.");
        ReadFieldIds = [.. fields.Distinct()];
    }
    public Guid? RecordId { get; private set; }
    public string? Sha256 { get; private set; }
    public string? DuplicateSignature { get; private set; }
    public string? SimilarityKey { get; private set; }
    public int? PageCount { get; private set; }
    public Guid? DuplicateOfId { get; private set; }
    public DateTime? ReadStartedAtUtc { get; private set; }
    public DateTime? ReadProviderAttemptedAtUtc { get; private set; }
    public string? ReadQuotaKeysJson { get; private set; }
    public Guid? ExtractionOperationId { get; private set; }
    public bool IsSpreadsheetContainer { get; private set; }
    public string? Read { get; private set; }
    public string? Proposed { get; private set; }
    public string? SearchText { get; private set; }

    public static FormDocument Receive(Guid fileId, Guid sourceMessageId, Guid conversationId, FormDocumentInbox inbox,
        Guid? senderUserId, Guid? senderContactId, DateTime receivedAtUtc, int? sourceRow = null, Guid? companyId = null)
    {
        if (fileId == Guid.Empty || sourceMessageId == Guid.Empty || conversationId == Guid.Empty)
            throw new ArgumentException("The document must identify its file and original message.");
        if (!Enum.IsDefined(inbox) || senderUserId == Guid.Empty || senderContactId == Guid.Empty ||
            (senderUserId is null) == (senderContactId is null)) throw new ArgumentException("The document must identify its sender.");
        if (receivedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(receivedAtUtc));
        if (sourceRow is <= 1) throw new ArgumentException("The header row is not a document.", nameof(sourceRow));
        if (companyId == Guid.Empty) throw new ArgumentException("The source company must be valid.", nameof(companyId));
        return new FormDocument
        {
            FileId = fileId,
            SourceMessageId = sourceMessageId,
            ConversationId = conversationId,
            Inbox = inbox,
            CompanyId = companyId,
            SenderUserId = senderUserId,
            SenderContactId = senderContactId,
            SourceRow = sourceRow,
            ReceivedAtUtc = receivedAtUtc,
            LastChangedAtUtc = receivedAtUtc,
            State = FormDocumentState.Received,
        };
    }

    public void ForgetSender()
    {
        SenderUserId = null;
        SearchText = null;
        SimilarityKey = null;
    }

    public bool BeginRead(string quotaKeysJson, DateTime nowUtc)
    {
        if (State != FormDocumentState.Received || ReadStartedAtUtc is not null) return false;
        ReadStartedAtUtc = nowUtc;
        ReadQuotaKeysJson = quotaKeysJson;
        LastChangedAtUtc = nowUtc;
        return true;
    }

    public bool MarkReadProviderAttempt(DateTime nowUtc)
    {
        if (State != FormDocumentState.Received || ReadStartedAtUtc is null) return false;
        ReadProviderAttemptedAtUtc ??= nowUtc;
        return true;
    }

    public void FinishUnread(FormDocumentUnreadReason? reason, DateTime nowUtc, int? pageCount = null)
    {
        if (State != FormDocumentState.Received) return;
        UnreadReason = reason;
        PageCount = pageCount;
        ExtractionOperationId = null;
        CloseReading(FormDocumentState.Unclassified, nowUtc);
    }

    public bool FinishClassified(string sha256, string read, IReadOnlyList<Guid> candidateIds, Guid? duplicateOfId, DateTime nowUtc,
        string? searchText = null, string? similarityKey = null, IReadOnlyList<Guid>? offeredChoices = null)
    {
        if (State != FormDocumentState.Received || ReadStartedAtUtc is null || Read is not null) return false;
        Sha256 = sha256;
        Read = read;
        var candidates = offeredChoices ?? candidateIds;
        CandidateDefinitionIds = candidates.Count == 0 ? null : [.. candidates];
        SearchText = searchText;
        DuplicateOfId = duplicateOfId;
        SimilarityKey = candidateIds.Count == 0 && duplicateOfId is null ? similarityKey : null;
        LastChangedAtUtc = nowUtc;
        ReadQuotaKeysJson = null;
        if (candidateIds.Count != 1 || duplicateOfId is not null) CloseReading(FormDocumentState.Unclassified, nowUtc);
        return true;
    }

    public bool CanResolveReadingChoice(DateTime nowUtc, FormDocumentLimits limits) =>
        State == FormDocumentState.Unclassified && Read is not null && DuplicateOfId is null && ExtractionOperationId is null
        && CandidateDefinitionIds is { Length: > 0 } && CanReclassify(nowUtc, limits);

    public Guid? ChooseReadingOption(Guid definitionId, Guid versionId, DateTime nowUtc, FormDocumentLimits limits)
    {
        if (!CanResolveReadingChoice(nowUtc, limits) || CandidateDefinitionIds?.Contains(definitionId) != true) return null;
        DefinitionId = definitionId;
        VersionId = versionId;
        CandidateDefinitionIds = null;
        SimilarityKey = null;
        ExtractionOperationId = Guid.CreateVersion7(nowUtc);
        CloseReading(FormDocumentState.Received, nowUtc);
        return ExtractionOperationId;
    }

    public bool DeclineReadingOptions(DateTime nowUtc, FormDocumentLimits limits)
    {
        if (!CanResolveReadingChoice(nowUtc, limits)) return false;
        CandidateDefinitionIds = null;
        CloseReading(FormDocumentState.Unclassified, nowUtc);
        return true;
    }

    public Guid? ChooseReadCandidate(Guid definitionId, Guid versionId, DateTime nowUtc)
    {
        if (State != FormDocumentState.Received || CandidateDefinitionIds?.Contains(definitionId) != true || ExtractionOperationId is not null)
            return null;
        DefinitionId = definitionId;
        VersionId = versionId;
        ExtractionOperationId = Guid.CreateVersion7(nowUtc);
        LastChangedAtUtc = nowUtc;
        return ExtractionOperationId;
    }

    public bool FinishExtracted(Guid operationId, string proposed, DateTime nowUtc, string? signature = null, Guid? duplicateOfId = null,
        string? searchText = null, string? updatedRead = null)
    {
        if (State != FormDocumentState.Received || ExtractionOperationId != operationId) return false;
        ExtractionOperationId = null;
        Proposed = proposed;
        Read = updatedRead ?? Read;
        SearchText = searchText ?? SearchText;
        CompleteProposal(signature, duplicateOfId, nowUtc);
        return true;
    }

    public Result<Guid> PlanReclassification(DateTime nowUtc, FormDocumentLimits limits)
    {
        if (!CanReclassify(nowUtc, limits)) return FormDocumentErrors.AlreadyResolved;
        if (string.IsNullOrWhiteSpace(Read) || IsSpreadsheetContainer) return FormDocumentErrors.ReadingUnavailable;
        if (ExtractionOperationId is not null) return RequestErrors.ConcurrencyConflict;
        DropUnusedAuthoringProposal();
        var operationId = Guid.CreateVersion7(nowUtc);
        ExtractionOperationId = operationId;
        return operationId;
    }

    public void CancelReclassification(Guid operationId)
    {
        if (ExtractionOperationId == operationId) ExtractionOperationId = null;
    }

    public static bool CanBeReclassified(FormDocumentState state) =>
        state is FormDocumentState.Received or FormDocumentState.Proposed or FormDocumentState.Unclassified;

    public bool CompleteReclassification(Guid operationId, Guid definitionId, Guid versionId, string proposed, DateTime nowUtc,
        FormDocumentLimits limits, string? signature, Guid? duplicateOfId, string? searchText)
    {
        if (ExtractionOperationId != operationId) return false;
        ExtractionOperationId = null;
        if (!CanReclassify(nowUtc, limits)) return false;
        if (DefinitionId != definitionId || VersionId != versionId) ReviewedValues = null;
        DefinitionId = definitionId;
        VersionId = versionId;
        CandidateDefinitionIds = [definitionId];
        Proposed = proposed;
        UnreadReason = null;
        SearchText = searchText;
        SimilarityKey = null;
        CompleteProposal(signature, duplicateOfId, nowUtc);
        return true;
    }

    private bool CanReclassify(DateTime nowUtc, FormDocumentLimits limits) =>
        RecordId is null && CanReclassify(State, LastChangedAtUtc, nowUtc, limits);

    public static bool CanReclassify(FormDocumentState state, DateTime lastChangedAtUtc, DateTime nowUtc, FormDocumentLimits limits) => state switch
    {
        FormDocumentState.Received => true,
        FormDocumentState.Proposed => nowUtc < lastChangedAtUtc.AddDays(limits.ProposedExpiryDays),
        FormDocumentState.Unclassified => nowUtc < lastChangedAtUtc.AddDays(limits.DiscardedRetentionDays),
        _ => false,
    };

    public FormDocument AddSpreadsheetRow(int sourceRow, Guid definitionId, Guid versionId, string read, string proposed,
        Guid? duplicateOfId, DateTime nowUtc, string? signature = null, string? searchText = null)
    {
        if (SourceRow is not null || State != FormDocumentState.Received || CandidateDefinitionIds?.Contains(definitionId) != true)
            throw new InvalidOperationException("The spreadsheet must have one sealed document definition.");
        IsSpreadsheetContainer = true;
        var row = Receive(FileId, SourceMessageId, ConversationId, Inbox, SenderUserId, SenderContactId, ReceivedAtUtc, sourceRow, CompanyId);
        row.DefinitionId = definitionId;
        row.VersionId = versionId;
        row.CandidateDefinitionIds = [definitionId];
        row.Read = read;
        row.Proposed = proposed;
        row.SearchText = searchText ?? SearchText;
        row.Sha256 = Sha256;
        row.CompleteProposal(signature, duplicateOfId, nowUtc);
        return row;
    }

    public void CompleteSpreadsheet(DateTime nowUtc)
    {
        if (IsSpreadsheetContainer) CloseReading(FormDocumentState.Unclassified, nowUtc);
    }

    private void CompleteProposal(string? signature, Guid? duplicateOfId, DateTime nowUtc)
    {
        DuplicateSignature = signature;
        DuplicateOfId = duplicateOfId;
        ExpiresAtUtc = duplicateOfId is null ? nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays) : null;
        CloseReading(duplicateOfId is null ? FormDocumentState.Proposed : FormDocumentState.Unclassified, nowUtc);
    }

    public DateTime? ProposalExpiryUtc(int days) => ExpiresAtUtc?.AddDays(days - FormDocumentLimits.Defaults.ProposedExpiryDays);

    public DateTime? UnclassifiedDeletionUtc(int days) => DeleteAtUtc?.AddDays(days - FormDocumentLimits.Defaults.DiscardedRetentionDays);

    public void ConfirmFromFlow(Guid recordId, DateTime nowUtc, string? signature = null, int? proposedExpiryDays = null)
    {
        if (recordId == Guid.Empty) throw new ArgumentException("A saved record is required.", nameof(recordId));
        if (State != FormDocumentState.Proposed || RecordId is not null || DuplicateOfId is not null
            || ProposalExpiryUtc(proposedExpiryDays ?? FormDocumentLimits.Defaults.ProposedExpiryDays) is not { } expires || expires <= nowUtc)
            throw new InvalidOperationException("The document is no longer available for confirmation.");
        RecordId = recordId;
        DuplicateSignature = signature ?? DuplicateSignature;
        ExpiresAtUtc = null;
        CloseReading(FormDocumentState.Confirmed, nowUtc);
    }

    private void CloseReading(FormDocumentState state, DateTime nowUtc)
    {
        State = state;
        LastChangedAtUtc = nowUtc;
        ReadQuotaKeysJson = null;
        DeleteAtUtc = state == FormDocumentState.Unclassified
            ? nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays) : null;
    }
}
