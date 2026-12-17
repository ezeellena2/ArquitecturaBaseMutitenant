using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    // Una página repetida no puede reabrir una extracción ya cerrada, aun cuando no haya propuesta.
    public Guid? LastPublishedRereadVersionId { get; private set; }

    private bool CanSchedulePublishedReread(Guid definitionId, DateTime nowUtc, FormDocumentLimits limits) =>
        BuiltDefinitionId == definitionId && State == FormDocumentState.Unclassified && !IsSpreadsheetContainer
        && ExtractionOperationId is null && CanReclassify(nowUtc, limits);

    public Result<Guid> PlanPublishedReread(Guid definitionId, Guid versionId, DateTime nowUtc, FormDocumentLimits limits)
    {
        if (versionId == Guid.Empty || LastPublishedRereadVersionId == versionId || !CanSchedulePublishedReread(definitionId, nowUtc, limits))
            return FormDocumentErrors.AlreadyResolved;
        var operation = Guid.CreateVersion7(nowUtc);
        LastPublishedRereadVersionId = versionId;
        ExtractionOperationId = operation;
        return operation;
    }

    public bool DeferPublishedReread(Guid operationId, Guid definitionId)
    {
        if (BuiltDefinitionId != definitionId || State != FormDocumentState.Unclassified || ExtractionOperationId != operationId)
            return false;
        ExtractionOperationId = null;
        // El cupo se comprueba antes de llamar al proveedor. Sigue habilitada la entrega diferida.
        LastPublishedRereadVersionId = null;
        UnreadReason = FormDocumentUnreadReason.RereadLimit;
        return true;
    }
}
