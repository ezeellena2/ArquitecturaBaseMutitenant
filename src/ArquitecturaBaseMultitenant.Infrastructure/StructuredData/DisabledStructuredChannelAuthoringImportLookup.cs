using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredChannelAuthoringImportLookup : IStructuredChannelAuthoringImportLookup
{
    public Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, bool forUpdate, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringProposal>(StructuredAuthoringErrors.ProposalNotFound));

    public Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringFile>(StructuredAuthoringErrors.ProposalNotFound));
}
