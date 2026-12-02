using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Messaging;

internal sealed class OutboxRetentionService(
    IOutboxRetentionRepository repository,
    IEnumerable<IOutboxRetentionParticipant> participants,
    IUnitOfWork unitOfWork,
    TimeProvider clock,
    ILogger<OutboxRetentionService> logger) : IOutboxRetentionService
{
    public Task<Result<OutboxRetentionPlan>> PlanExpiredBatchAsync(IReadOnlyCollection<Guid> excludedIds, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<OutboxRetentionPlan>(logger, clock, "OutboxRetentionPlan", async () =>
        {
            var cutoffUtc = clock.GetUtcNow().UtcDateTime - OutboxRetentionPolicy.RetentionPeriod;
            var batch = await repository.ListExpiredBatchAsync(cutoffUtc, OutboxRetentionPolicy.BatchSize, excludedIds, cancellationToken);
            if (batch.Count == 0) return new OutboxRetentionPlan([], []);
            // Cada participante aporta su mapa de fila a organización; dos que nombran la misma organización se suman.
            var itemsByOrganization = new SortedDictionary<Guid, SortedSet<Guid>>();
            foreach (var participant in participants)
                foreach (var organization in await participant.ResolveOrganizationsAsync(batch, cancellationToken))
                {
                    if (!itemsByOrganization.TryGetValue(organization.OrganizationId, out var itemIds))
                        itemsByOrganization.Add(organization.OrganizationId, itemIds = []);
                    itemIds.UnionWith(organization.ItemIds);
                }
            return new OutboxRetentionPlan(batch,
                [.. itemsByOrganization.Select(pair => new OutboxRetentionOrganization(pair.Key, [.. pair.Value]))]);
        });

    public Task<Result> ConsolidateOrganizationBatchAsync(Guid organizationId, IReadOnlyList<OutboxRetentionItem> items,
        CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, clock, "OutboxRetentionConsolidateOrganization", async () =>
        {
            if (items.Count == 0) return Result.Success();
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                foreach (var participant in participants)
                    await participant.ConsolidateOrganizationAsync(organizationId, items, ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, cancellationToken);
        });

    public Task<Result<IReadOnlyList<Guid>>> PurgeBatchAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        OperationLog.RunAsync<IReadOnlyList<Guid>>(logger, clock, "OutboxRetentionPurge", async () =>
        {
            if (ids.Count == 0) return Result.Success<IReadOnlyList<Guid>>([]);
            var cutoffUtc = clock.GetUtcNow().UtcDateTime - OutboxRetentionPolicy.RetentionPeriod;
            return await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                var locked = await repository.LockExpiredBatchByIdsAsync(ids, cutoffUtc, ct);
                if (locked.Count == 0) return Result.Success<IReadOnlyList<Guid>>([]);
                foreach (var participant in participants)
                    await participant.ConsolidateGlobalAsync(locked, ct);
                Guid[] purged = [.. locked.Select(item => item.Id)];
                await repository.DeleteByIdsAsync(purged, cutoffUtc, ct);
                return Result.Success<IReadOnlyList<Guid>>(purged);
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
