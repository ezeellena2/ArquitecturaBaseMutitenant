using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentRepository
{
    Task LockSourceAsync(Guid sourceMessageId, CancellationToken ct);
    Task<Guid?> FindReceiptAsync(Guid sourceMessageId, CancellationToken ct);
    Task<FormDocument?> GetForUpdateAsync(Guid id, CancellationToken ct);
    Task<FormDocument?> FindSnapshotAsync(Guid id, CancellationToken ct);
    Task<FormDocumentWorkRow?> FindWorkAsync(Guid id, CancellationToken ct);
    Task<Guid?> FindDuplicateAsync(Guid exceptId, Guid? companyId, string sha256, CancellationToken ct);
    Task<FormDocumentDuplicateNoticeRow?> FindOwnDuplicateNoticeAsync(Guid duplicateId, Guid? userId, Guid? contactId, CancellationToken ct);
    Task LockHashAsync(string sha256, CancellationToken ct);
    Task LockSignaturesAsync(IReadOnlyCollection<string> signatures, CancellationToken ct);
    Task<IReadOnlyDictionary<string, Guid>> ListSignaturesAsync(Guid definitionId, Guid? companyId, Guid excludedId,
        IReadOnlyCollection<string> signatures, CancellationToken ct);
    Task<IReadOnlyList<FormDocument>> ListBySenderForUpdateAsync(Guid userId, CancellationToken ct);
    void Add(FormDocument document);
    void Remove(FormDocument document);
}

public sealed record FormDocumentDuplicateNoticeRow(DateTime ReceivedAtUtc, FormDocumentState State, string? Prefix, int? Number,
    DateTime? SubmittedAtUtc);

public sealed record FormDocumentWorkRow(Guid FileId, Guid ConversationId, Guid SourceMessageId, Guid? CompanyId,
    Guid? SenderUserId, Guid? SenderContactId, FormDocumentState State,
    string? Read, Guid? DefinitionId, Guid? VersionId, Guid? ExtractionOperationId, DateTime LastChangedAtUtc)
{
    public override string ToString() => nameof(FormDocumentWorkRow);
}
