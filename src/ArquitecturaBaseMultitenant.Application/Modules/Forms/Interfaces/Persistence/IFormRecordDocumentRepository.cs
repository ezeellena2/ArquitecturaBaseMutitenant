using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordDocumentRepository
{
    /// <summary>La copia en la primera cultura de <paramref name="cultures"/> que tenga, en el orden de respaldo de quien la pide.</summary>
    Task<FormRecordDocument?> FindDownloadAsync(Guid formId, Guid recordId, Guid? documentId, IReadOnlyList<string> cultures,
        Guid? ownerUserId, CancellationToken ct);
    Task<FormRecordDocument?> FindLinkedFileAsync(Guid formId, Guid recordId, Guid fileId, Guid? ownerUserId, CancellationToken ct);
    Task<FormRecordDocument?> FindByFileAsync(Guid fileId, CancellationToken ct);
    /// <summary>El PDF del «Armar el PDF» anterior, en la primera cultura de <paramref name="cultures"/> que tenga.</summary>
    Task<FormRecordDocument?> FindAttachmentAsync(FormActionExecution notice, IReadOnlyList<string> cultures, CancellationToken ct);
    /// <summary>Si el «Armar el PDF» anterior de la regla de <paramref name="notice"/> ya dejó su PDF, en cualquier idioma.</summary>
    Task<bool> HasAttachmentSourceAsync(FormActionExecution notice, CancellationToken ct);
    Task<Guid?> FindApproverAsync(Guid recordId, CancellationToken ct);
    Task<IReadOnlyList<FormRecordDocument>> ListByExecutionAsync(Guid executionId, CancellationToken ct);
    Task<IReadOnlyList<FormRecordDocument>> ListByLocationAccountAsync(Guid userId, CancellationToken ct);
    void Add(FormRecordDocument document);
    void Remove(FormRecordDocument document);
}
