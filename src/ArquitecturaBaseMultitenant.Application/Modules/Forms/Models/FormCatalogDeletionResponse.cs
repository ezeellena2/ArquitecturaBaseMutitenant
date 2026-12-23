using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public enum FormCatalogDeletionReason
{
    PendingProposal,
    ExternalSource,
    Used,
    HistoryIncomplete,
}

public sealed record FormCatalogDeletionResponse(bool CanDelete, uint Version, int OwnOptionCount, FormCatalogDeletionReason? Reason);

/// <summary>Una referencia alcanza para bloquear. Su ausencia no demuestra que nunca existió.</summary>
public sealed record FormCatalogDeletionRow(uint Version, FormCatalogSource Source, FormCatalogProposalState? ProposalState,
    int OptionCount, bool HasKnownUse, bool HasEligibleHistory);
