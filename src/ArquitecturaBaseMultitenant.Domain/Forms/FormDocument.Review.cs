using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public Guid? ReviewedByUserId { get; private set; }
    public DateTime? ReviewedAtUtc { get; private set; }

    /// <summary>Sella la autoría cuando un operador autorizado pasa una respuesta desde la bandeja.</summary>
    public Result MarkConfirmed(Guid recordId, Guid reviewerUserId, DateTime nowUtc,
        string? signature = null, Guid? duplicateOfId = null)
    {
        if (recordId == Guid.Empty) throw new ArgumentException("A saved record is required.", nameof(recordId));
        if (reviewerUserId == Guid.Empty) throw new ArgumentException("A reviewer is required.", nameof(reviewerUserId));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        // La política de la captura verifica la vigencia efectiva bajo el candado del documento.
        if (State is not (FormDocumentState.Proposed or FormDocumentState.Unclassified) || RecordId is not null || IsSpreadsheetContainer)
            return FormDocumentErrors.AlreadyResolved;

        RecordId = recordId;
        DuplicateSignature = signature;
        DuplicateOfId = duplicateOfId;
        ReviewedByUserId = reviewerUserId;
        ReviewedAtUtc = nowUtc;
        ExpiresAtUtc = null;
        DeleteAtUtc = null;
        CloseReading(FormDocumentState.Confirmed, nowUtc);
        return Result.Success();
    }
}
