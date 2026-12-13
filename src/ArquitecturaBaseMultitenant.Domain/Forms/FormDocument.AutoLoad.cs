using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public Result MarkAutoLoaded(Guid recordId, DateTime nowUtc, string? signature)
    {
        if (recordId == Guid.Empty) throw new ArgumentException("A saved record is required.", nameof(recordId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        if (State != FormDocumentState.Proposed || RecordId is not null || DuplicateOfId is not null || IsSpreadsheetContainer)
            return FormDocumentErrors.AlreadyResolved;

        RecordId = recordId;
        DuplicateSignature = signature;
        ExpiresAtUtc = null;
        DeleteAtUtc = null;
        CloseReading(FormDocumentState.AutoLoaded, nowUtc);
        return Result.Success();
    }
}
