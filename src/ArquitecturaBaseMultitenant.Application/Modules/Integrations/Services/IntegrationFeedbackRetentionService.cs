using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationFeedbackRetentionService(IIntegrationFeedbackReader reader,
    IIntegrationFeedbackRepository repository, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<IntegrationFeedbackRetentionService> logger) : IIntegrationFeedbackRetentionJobWork
{
    private const int BatchSize = 1000;

    public Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietValueAsync(logger, clock, "ListOrganizationsWithExpiredIntegrationFeedback", async () =>
            await reader.ListOrganizationsWithExpiredAsync(await CutoffAsync(cancellationToken), cancellationToken));

    public Task<Result<int>> PurgeExpiredAsync(CancellationToken cancellationToken) =>
        OperationLog.RunQuietAsync<int>(logger, clock, "PurgeExpiredIntegrationFeedback", async () =>
        {
            var beforeUtc = await CutoffAsync(cancellationToken);
            return await unitOfWork.ExecuteInTransactionAsync<Result<int>>(
                async ct => await repository.RemoveExpiredBatchAsync(beforeUtc, BatchSize, ct),
                CommitPolicy.OnSuccess, cancellationToken);
        });

    private async Task<DateTime> CutoffAsync(CancellationToken cancellationToken)
    {
        var days = await reader.FindRetentionDaysAsync(cancellationToken);
        return clock.GetUtcNow().UtcDateTime.AddDays(-days);
    }
}
