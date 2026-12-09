using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Notifications;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialExpiryService(IIntegrationCredentialExpiryRepository expiries,
    IPlatformTenantFeatureAvailability features, ITenantContext tenant, ILiveNoticeOutbox liveNotices, IUnitOfWork unitOfWork,
    TimeProvider timeProvider, ILogger<IntegrationCredentialExpiryService> logger) : IIntegrationCredentialExpiryService
{
    private const int BatchSize = 100;

    public Task<Result<int>> NotifyAsync(CancellationToken cancellationToken) =>
        OperationLog.RunAsync<int>(logger, timeProvider, "NotifyExpiringIntegrationCredentials", async () =>
        {
            var tenantId = tenant.RequiredTenantId;
            if (!await features.IsBusinessModuleEnabledAsync(tenantId, IntegrationsFeature.Key, cancellationToken))
                return 0;
            var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
            var cutoffUtc = nowUtc.AddDays(IntegrationCredential.ExpiryNoticeDays);
            return await unitOfWork.ExecuteInTransactionAsync<Result<int>>(async ct =>
            {
                var due = await expiries.LockUnreportedAsync(nowUtc, cutoffUtc, BatchSize, ct);
                var address = LiveNoticeAddress.Tenant(tenantId);
                var notified = 0;
                foreach (var secret in due)
                {
                    if (!secret.RecordExpiryNotice()) continue;
                    liveNotices.Add(address, new LiveNotice(LiveNoticeKind.IntegrationCredentialExpiry, secret.CredentialId));
                    notified++;
                }
                return notified;
            }, CommitPolicy.OnSuccess, cancellationToken);
        });
}
