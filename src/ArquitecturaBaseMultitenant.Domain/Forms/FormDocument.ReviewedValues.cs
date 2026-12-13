using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public string? ReviewedValues { get; private set; }

    public Result UpdateReviewedValues(string reviewedValues, DateTime nowUtc)
    {
        if (State != FormDocumentState.Proposed || RecordId is not null) return FormDocumentErrors.AlreadyResolved;
        ArgumentException.ThrowIfNullOrWhiteSpace(reviewedValues);
        ReviewedValues = reviewedValues;
        LastChangedAtUtc = nowUtc;
        ExpiresAtUtc = nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays);
        return Result.Success();
    }
}
