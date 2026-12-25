using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Legal;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Legal;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Services.Legal;

/// <summary>Reclama bajas vencidas y procesa cada tenant en una transacción con alcance propio antes del cierre global.</summary>
internal sealed class AccountDeletionProcessingService(IAccountDeletionRepository repository,
    AccountDeletionProcessor processor, ITenantScope tenantScope, IConsumerDataRetentionReader retentions,
    IConsumerDataRetentionRepository retentionRepository, IConsumerCopyDeletion consumerCopies,
    IUnitOfWork unitOfWork, TimeProvider timeProvider,
    ILogger<AccountDeletionProcessingService> logger) : IAccountDeletionProcessingService
{
    private const int RetentionPageSize = 100;

    public Task<Result<AccountDeletionClaim?>> ClaimNextAsync(CancellationToken ct) =>
        OperationLog.RunAsync<AccountDeletionClaim?>(logger, timeProvider, "ClaimAccountDeletion", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<AccountDeletionClaim?>>(async innerCt =>
            {
                var leaseId = Guid.CreateVersion7();
                var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                var userId = await repository.ClaimAsync(leaseId, nowUtc, nowUtc + AccountDeletionProcessor.LeaseDuration, innerCt);
                return Result.Success(userId is { } claimed ? new AccountDeletionClaim(claimed, leaseId) : null);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result<AccountDeletionWork>> PlanAsync(AccountDeletionClaim claim, CancellationToken ct) =>
        OperationLog.RunAsync(logger, timeProvider, "PlanAccountDeletion", () => unitOfWork.ExecuteInTransactionAsync(
            innerCt => processor.PlanAsync(claim, timeProvider.GetUtcNow().UtcDateTime, innerCt), CommitPolicy.OnSuccess, ct));

    public Task<Result> ProcessTenantAsync(AccountDeletionWork work, AccountDeletionTenantRow tenant, CancellationToken ct) =>
        OperationLog.RunAsync(logger, timeProvider, "ProcessAccountDeletionTenant", async () =>
        {
            if (!work.Tenants.Contains(tenant)) throw new InvalidOperationException("The tenant must belong to the claimed work.");
            using var scope = tenantScope.Enter(tenant.TenantId, tenant.Kind);
            var result = await unitOfWork.ExecuteInTransactionAsync(
                innerCt => processor.ProcessTenantAsync(work, tenant, timeProvider.GetUtcNow().UtcDateTime, innerCt), CommitPolicy.OnSuccess, ct);
            return result;
        });

    public Task<Result<ConsumerDataRetentionPage>> ListExpiredRetentionsAsync(RetentionCursor? after, CancellationToken ct) =>
        OperationLog.RunAsync<ConsumerDataRetentionPage>(logger, timeProvider, "ListExpiredConsumerRetentions", async () =>
        {
            var rows = await retentions.ListExpiredAsync(timeProvider.GetUtcNow().UtcDateTime, after, RetentionPageSize, ct);
            return new ConsumerDataRetentionPage(rows,
                rows.Count < RetentionPageSize ? null : new RetentionCursor(rows[^1].RetainUntilUtc, rows[^1].RetentionId));
        });

    public Task<Result> ProcessRetentionAsync(ConsumerDataRetentionRow expired, CancellationToken ct) =>
        OperationLog.RunAsync(logger, timeProvider, "ProcessConsumerRetention", async () =>
        {
            using var scope = tenantScope.Enter(expired.ConsumerTenantId);
            return await unitOfWork.ExecuteInTransactionAsync(async innerCt =>
            {
                var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
                var retention = await retentionRepository.GetForProcessingAsync(expired, nowUtc, innerCt);
                if (retention is null) return Result.Success();
                await consumerCopies.ReplaceAsync(retention.EntityTypeKey, retention.EntityId,
                    retention.ConsumerTenantId, retention.BusinessTenantId, innerCt);
                retention.MarkCopyReplaced(nowUtc);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
        });

    public Task<Result> CompleteAsync(AccountDeletionWork work, CancellationToken ct) =>
        OperationLog.RunAsync(logger, timeProvider, "CompleteAccountDeletion", async () =>
        {
            var result = await unitOfWork.ExecuteInTransactionAsync(
                innerCt => processor.CompleteAsync(work, timeProvider.GetUtcNow().UtcDateTime, innerCt), CommitPolicy.OnSuccess, ct);
            return result;
        });
}
