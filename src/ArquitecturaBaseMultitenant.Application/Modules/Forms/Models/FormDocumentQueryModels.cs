using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

/// <summary>Conserva la diferencia entre una lista omitida y una vacía para detectar combinaciones con el filtro anterior.</summary>
public sealed record FormDocumentSearchRequest : PagedRequest
{
    public static IReadOnlyCollection<string> SortableFields { get; } =
        ["formName", "sender", "senderKind", "receivedAtUtc", "state", "company", "record", "deleteAtUtc"];

    public Guid? Form { get; init; }
    public IReadOnlyList<Guid>? Forms { get; init; }
    public FormRespondentKind? SenderKind { get; init; }
    public IReadOnlyList<FormRecordRespondentInput?> Senders { get; init; } = [];
    public FormRecordReceivedInput? Received { get; init; }
    public IReadOnlyList<FormDocumentState> States { get; init; } = [];
    public IReadOnlyList<string> Companies { get; init; } = [];

    public override string ToString() => nameof(FormDocumentSearchRequest);
}

public sealed record FormDocumentSenderOptionsRequest : PagedRequest
{
    public override string ToString() => nameof(FormDocumentSenderOptionsRequest);
}

public sealed record FormDocumentQuery(
    FormDocumentSearchRequest Request,
    Guid[] SenderMembers,
    Guid[] SenderContacts,
    DateTime? ReceivedFromUtc,
    DateTime? ReceivedUntilUtc,
    Guid[] CompanyIds,
    bool IncludeOrganization,
    bool IncludeContactNames);

public sealed record FormDocumentListRow
{
    public required Guid Id { get; init; }
    public required string FileName { get; init; }
    public required string MediaType { get; init; }
    public string? FormName { get; init; }
    public required FormRespondentKind SenderKind { get; init; }
    public Guid? SenderId { get; init; }
    public string? SenderName { get; init; }
    public required DateTime ReceivedAtUtc { get; init; }
    public required FormDocumentState State { get; init; }
    public Guid? RecordId { get; init; }
    public Guid? RecordDefinitionId { get; init; }
    public string? RecordPrefix { get; init; }
    public int? RecordNumber { get; init; }
    public DateTime? RecordSubmittedAtUtc { get; init; }
    public Guid? CompanyId { get; init; }
    public string? CompanyName { get; init; }
    public required FormDocumentInbox Inbox { get; init; }
    public FormDocumentUnreadReason? UnreadReason { get; init; }
    public FormDocumentDiscardReason? DiscardReason { get; init; }
    public int? DiscardedExpiryDays { get; init; }
    public string? Proposed { get; init; }
    public string? ReviewedValues { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
    public DateTime? DeleteAtUtc { get; init; }
    public required uint Version { get; init; }

    public override string ToString() => nameof(FormDocumentListRow);
}

public sealed record FormDocumentDetailRow(FormDocumentListRow Row, Guid? DefinitionId, FormVersion? Version,
    string? Proposed, IReadOnlyList<FormDocumentReferenceResponse> Candidates, FormDocumentRecordResponse? DuplicateOf,
    long ByteLength)
{
    public override string ToString() => nameof(FormDocumentDetailRow);
}

public sealed record FormDocumentPendingRow(int Count, DateTime LastChangedAtUtc, Guid? DocumentId = null);
