using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordDocumentRepository
{
    Task<FormRecordDocument?> FindDownloadAsync(Guid formId, Guid recordId, Guid? documentId, string culture,
        Guid? ownerUserId, CancellationToken ct);
    Task<FormRecordDocument?> FindLinkedFileAsync(Guid formId, Guid recordId, Guid fileId, Guid? ownerUserId, CancellationToken ct);
    Task<FormRecordDocument?> FindByFileAsync(Guid fileId, CancellationToken ct);
    Task<FormRecordDocument?> FindAttachmentAsync(FormActionExecution notice, string culture, CancellationToken ct);
    /// <summary>Si el «Armar el PDF» anterior de la regla de <paramref name="notice"/> ya dejó su PDF, en cualquier idioma.</summary>
    Task<bool> HasAttachmentSourceAsync(FormActionExecution notice, CancellationToken ct);
    Task<Guid?> FindApproverAsync(Guid recordId, CancellationToken ct);
    Task<IReadOnlyList<FormRecordDocument>> ListByExecutionAsync(Guid executionId, CancellationToken ct);
    Task<IReadOnlyList<FormRecordDocument>> ListByLocationAccountAsync(Guid userId, CancellationToken ct);
    void Add(FormRecordDocument document);
    void Remove(FormRecordDocument document);
}
