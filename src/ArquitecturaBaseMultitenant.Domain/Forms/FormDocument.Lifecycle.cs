using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public sealed partial class FormDocument
{
    public FormDocumentState? StateBeforeDiscard { get; private set; }

    public Result Discard(DateTime nowUtc, FormDocumentLimits? limits = null)
    {
        limits ??= FormDocumentLimits.Defaults;
        if (State == FormDocumentState.Proposed && ProposalExpiryUtc(limits.ProposedExpiryDays) <= nowUtc
            || State == FormDocumentState.Unclassified && UnclassifiedDeletionUtc(limits.DiscardedRetentionDays) <= nowUtc)
            return FormDocumentErrors.AlreadyResolved;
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

    public Result Reopen(DateTime nowUtc, FormDocumentLimits? limits = null)
    {
        limits ??= FormDocumentLimits.Defaults;
        if (RecordId is not null) return FormDocumentErrors.AlreadyResolved;
        if (State == FormDocumentState.Proposed && ProposalExpiryUtc(limits.ProposedExpiryDays) is { } expiry && expiry <= nowUtc)
        {
            if (expiry.AddDays(limits.DiscardedRetentionDays) <= nowUtc) return FormDocumentErrors.AlreadyResolved;
        }
        else
        {
            if (State is FormDocumentState.Discarded or FormDocumentState.Unclassified
                && UnclassifiedDeletionUtc(limits.DiscardedRetentionDays) <= nowUtc) return FormDocumentErrors.AlreadyResolved;
            if (State != FormDocumentState.Discarded) return FormDocumentErrors.NotDiscarded;

            State = DiscardReason == FormDocumentDiscardReason.Expired || StateBeforeDiscard == FormDocumentState.Proposed
                || StateBeforeDiscard is null && VersionId is not null ? FormDocumentState.Proposed : FormDocumentState.Unclassified;
        }

        // Una extracción encargada antes de vencer o descartar no pertenece a la nueva vigencia.
        ExtractionOperationId = null;
        StateBeforeDiscard = null;
        DiscardedExpiryDays = null;
        DiscardReason = null;
        LastChangedAtUtc = nowUtc;
        ExpiresAtUtc = State == FormDocumentState.Proposed
            ? nowUtc.AddDays(FormDocumentLimits.Defaults.ProposedExpiryDays) : null;
        DeleteAtUtc = State == FormDocumentState.Unclassified
            ? nowUtc.AddDays(FormDocumentLimits.Defaults.DiscardedRetentionDays) : null;
        return Result.Success();
    }
}
