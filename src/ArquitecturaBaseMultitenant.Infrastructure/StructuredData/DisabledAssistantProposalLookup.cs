using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledAssistantProposalLookup : IAssistantProposalLookup
{
    public Task<Result<StructuredAuthoringProposal>> FindAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringProposal>(TenantErrors.NotFound));

    public Task<Result<StructuredAuthoringProposal>> LockAsync(Guid turnId, Guid proposalId, CancellationToken ct) =>
        FindAsync(turnId, proposalId, ct);

    public Task<Result<StructuredAuthoringFile>> ReadSpreadsheetAsync(StructuredAuthoringSpreadsheet spreadsheet, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringFile>(TenantErrors.NotFound));
}
