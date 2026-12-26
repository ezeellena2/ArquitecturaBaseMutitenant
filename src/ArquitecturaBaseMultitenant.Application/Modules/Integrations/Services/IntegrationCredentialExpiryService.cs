using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialExpiryService(IIntegrationCredentialExpiryRepository expiries, IntegrationCredentialExpiryIssuer issuer,
    IPlatformTenantFeatureAvailability features, ITenantContext tenant, ILiveNoticeOutbox liveNotices, IUnitOfWork unitOfWork,
    TimeProvider timeProvider, ILogger<IntegrationCredentialExpiryService> logger) : IIntegrationCredentialExpiryService
{
    private const int BatchSize = 100;

    public Task<Result> ConsumeAsync(CheckIntegrationCredentialExpiries message, CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "NotifyExpiringIntegrationCredentials", async () =>
        {
            ArgumentNullException.ThrowIfNull(message);
            // Con el módulo apagado no se avisa ni se marca nada: prenderlo deja otro aviso.
            if (!await features.IsBusinessModuleEnabledAsync(tenant.RequiredTenantId, IntegrationsFeature.Key, cancellationToken))
                return Result.Success();
            for (var more = true; more;)
            {
                var notified = await NotifyBatchAsync(message.DueUtc, cancellationToken);
                if (notified.IsFailure) return notified;
                more = notified.Value == BatchSize;
            }

            return Result.Success();
        });

    public Task<Result> RequestPendingAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync(logger, timeProvider, "RequestPendingCredentialExpiries", () => unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await issuer.SchedulePendingAsync(ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, cancellationToken));

    private Task<Result<int>> NotifyBatchAsync(DateTime dueUtc, CancellationToken cancellationToken) =>
        unitOfWork.ExecuteInTransactionAsync<Result<int>>(async ct =>
        {
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            // Si el reloj de esta copia atrasa apenas, igual vale la fecha del aviso.
            var cutoffUtc = (dueUtc > nowUtc ? dueUtc : nowUtc).AddDays(IntegrationCredential.ExpiryNoticeDays);
            var due = await expiries.LockUnreportedAsync(nowUtc, cutoffUtc, BatchSize, ct);
            var address = LiveNoticeAddress.Tenant(tenant.RequiredTenantId);
            var notified = 0;
            foreach (var secret in due)
            {
                if (!secret.RecordExpiryNotice()) continue;
                liveNotices.Add(address, new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, secret.CredentialId));
                notified++;
            }

            return notified;
        }, CommitPolicy.OnSuccess, cancellationToken);
}
