using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Los sellos almacenados usan los días de entrada. El corte se calcula una sola vez por consulta.</summary>
internal sealed record FormDocumentWindow(FormDocumentLimits Limits, DateTime NowUtc)
{
    internal int ProposalShift => Limits.ProposedExpiryDays - FormDocumentLimits.Defaults.ProposedExpiryDays;
    internal int DeleteShift => Limits.DiscardedRetentionDays - FormDocumentLimits.Defaults.DiscardedRetentionDays;
    internal DateTime ProposalCutoff => NowUtc.AddDays(-ProposalShift);
    internal DateTime DeleteCutoff => NowUtc.AddDays(-DeleteShift);
    internal DateTime ExpiredCutoff => ProposalCutoff.AddDays(-Limits.DiscardedRetentionDays);

    internal IQueryable<FormDocument> Retained(IQueryable<FormDocument> documents) =>
        documents.Where(row => (row.State != FormDocumentState.Proposed || row.ExpiresAtUtc > ExpiredCutoff)
            && (row.State != FormDocumentState.Discarded && row.State != FormDocumentState.Unclassified
                || row.DeleteAtUtc > DeleteCutoff));
}
