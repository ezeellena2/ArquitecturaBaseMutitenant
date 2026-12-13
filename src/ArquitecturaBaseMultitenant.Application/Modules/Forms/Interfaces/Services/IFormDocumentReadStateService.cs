using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Los cambios de estado se sellan en fases breves alrededor de un efecto externo.</summary>
internal interface IFormDocumentReadStateService
{
    Task<Result<bool>> BeginAsync(Guid documentId, StructuredRecipient sender, string timeZoneId, CancellationToken ct,
        StructuredDocumentOrigin? origin = null);
    Task<Result<bool>> MarkProviderAttemptAsync(Guid documentId, CancellationToken ct);
    Task<Result> StopAsync(Guid documentId, FormDocumentUnreadReason? reason, bool onlyBeforeClassification, int? pageCount,
        Guid? operationId, bool pdfReadLimitExceeded, CancellationToken ct, StructuredDocumentOrigin? origin = null,
        StructuredDocumentMessageKind? message = null);
    Task<Result> SaveClassificationAsync(ReadFormDocument job, string hash, StructuredDocumentClassification classification,
        IReadOnlyList<FormDocumentCandidate> candidates, CancellationToken ct, StructuredDocumentOrigin? origin = null);
    Task<Result> SaveExtractionAsync(ExtractFormDocument job, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentCheckedValue> values, FormDocumentLimits limits, CancellationToken ct,
        StructuredDocumentOrigin? origin = null, string? explanation = null);
    Task<Result> CancelReclassificationAsync(Guid documentId, Guid operationId, CancellationToken ct);
    Task<Result> SaveSpreadsheetAsync(ReadFormDocument job, string hash, FormDocumentCandidate candidate,
        IReadOnlyList<FormDocumentSheetValueRow> rows, int maximumAutomaticRows, CancellationToken ct, StructuredDocumentOrigin? origin = null);
}
