namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    /// <summary>El plazo aplicado al vencer esta propuesta. Se conserva aunque la organización cambie su configuración.</summary>
    public int? DiscardedExpiryDays { get; private set; }

    public bool Expire(DateTime proposedBeforeUtc, DateTime nowUtc, int expiryDays)
    {
        if (State != FormDocumentState.Proposed || ExpiresAtUtc is not { } expires || expires > proposedBeforeUtc)
            return false;

        State = FormDocumentState.Discarded;
        DiscardReason = FormDocumentDiscardReason.Expired;
        DiscardedExpiryDays = expiryDays;
        DeleteAtUtc = nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays);
        LastChangedAtUtc = nowUtc;
        return true;
    }
}
