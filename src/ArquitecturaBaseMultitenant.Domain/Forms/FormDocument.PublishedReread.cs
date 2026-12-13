using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public bool CanSchedulePublishedReread(Guid definitionId, DateTime nowUtc, FormDocumentLimits limits) =>
        BuiltDefinitionId == definitionId && State == FormDocumentState.Unclassified && !IsSpreadsheetContainer
        && ExtractionOperationId is null && CanReclassify(nowUtc, limits);

    public Result<Guid> PlanPublishedReread(Guid definitionId, DateTime nowUtc, FormDocumentLimits limits)
    {
        if (!CanSchedulePublishedReread(definitionId, nowUtc, limits)) return FormDocumentErrors.AlreadyResolved;
        var operation = Guid.CreateVersion7(nowUtc);
        ExtractionOperationId = operation;
        return operation;
    }

    public bool DeferPublishedReread(Guid operationId, Guid definitionId)
    {
        if (BuiltDefinitionId != definitionId || State != FormDocumentState.Unclassified || ExtractionOperationId != operationId)
            return false;
        ExtractionOperationId = null;
        UnreadReason = FormDocumentUnreadReason.RereadLimit;
        return true;
    }
}
