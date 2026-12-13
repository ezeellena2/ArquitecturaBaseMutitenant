using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredAuthoring : IStructuredAuthoring
{
    public Task<Result<StructuredAuthoringSnapshot>> ReadAsync(StructuredAuthoringRead read, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringSnapshot>(TenantErrors.NotFound));
    public Task<Result<StructuredAuthoringSpreadsheetSample>> ReadSpreadsheetAsync(string fileName, Stream content, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringSpreadsheetSample>(TenantErrors.NotFound));
    public Task<Result<StructuredAuthoringPreparedExample>> PrepareExampleAsync(string mediaType, Stream content,
        bool includeTemplates, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringPreparedExample>(TenantErrors.NotFound));
    public Task<Result<StructuredAuthoringDraft>> ProposeAsync(StructuredAuthoringRequest request, CancellationToken ct) =>
        Task.FromResult(Result.Failure<StructuredAuthoringDraft>(TenantErrors.NotFound));
    public Task<Result> CheckDeclineAsync(StructuredAuthoringDecline decline, CancellationToken ct) =>
        Task.FromResult(Result.Failure(TenantErrors.NotFound));
    public Task<IReadOnlyList<StructuredAuthoringAvailability>> InspectAsync(IReadOnlyCollection<StructuredAuthoringStateCheck> proposals,
        CancellationToken ct) => Task.FromResult<IReadOnlyList<StructuredAuthoringAvailability>>(
            [.. proposals.Select(row => new StructuredAuthoringAvailability(row.ProposalId, Unavailable: StructuredAuthoringUnavailable.Module))]);

    public Task<Result<IReadOnlyList<StructuredAuthoringOutcome>>> GetOutcomesAsync(IReadOnlyCollection<Guid> proposalIds,
        CancellationToken ct) => Task.FromResult(Result.Success<IReadOnlyList<StructuredAuthoringOutcome>>([]));
}
