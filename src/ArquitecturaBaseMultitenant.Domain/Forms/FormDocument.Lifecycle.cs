using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public FormDocumentState? StateBeforeDiscard { get; private set; }

    public Result Discard(DateTime nowUtc)
    {
        if (State is not (FormDocumentState.Proposed or FormDocumentState.Unclassified) || RecordId is not null)
            return FormDocumentErrors.AlreadyResolved;
        DropUnusedAuthoringProposal();
        StateBeforeDiscard = State;
        State = FormDocumentState.Discarded;
        DiscardReason = FormDocumentDiscardReason.Manual;
        DeleteAtUtc = nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays);
        LastChangedAtUtc = nowUtc;
        return Result.Success();
    }

    public Result Reopen(DateTime nowUtc)
    {
        if (State != FormDocumentState.Discarded) return FormDocumentErrors.NotDiscarded;

        State = DiscardReason == FormDocumentDiscardReason.Expired || StateBeforeDiscard == FormDocumentState.Proposed
            || StateBeforeDiscard is null && VersionId is not null ? FormDocumentState.Proposed : FormDocumentState.Unclassified;
        StateBeforeDiscard = null;
        DiscardReason = null;
        LastChangedAtUtc = nowUtc;
        ExpiresAtUtc = State == FormDocumentState.Proposed
            ? nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays) : null;
        DeleteAtUtc = State == FormDocumentState.Unclassified
            ? nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays) : null;
        return Result.Success();
    }
}
