using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;

internal sealed partial class IntegrationCredentialExpiryJob(IServiceScopeFactory scopes, TenantJobRunner runner,
    TimeProvider clock, ILogger<IntegrationCredentialExpiryJob> logger) : IScheduledJob
{
    public static string Id => "integrations.expiry";

    public static string Cron => "30 3 * * *";

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> expiring;
        IReadOnlyList<Guid> withFeedback;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            expiring = await discovery.ServiceProvider.GetRequiredService<IIntegrationCredentialExpiryRepository>()
                .ListOrganizationsAsync(nowUtc, nowUtc.AddDays(IntegrationCredential.ExpiryNoticeDays), cancellationToken);
            var feedbackWork = discovery.ServiceProvider.GetService<IIntegrationFeedbackRetentionJobWork>();
            withFeedback = feedbackWork is null ? [] : await feedbackWork.ListOrganizationIdsAsync(cancellationToken);
        }

        await runner.RunAsync(expiring, (services, ct) => DrainAsync(
            services.GetRequiredService<IIntegrationCredentialExpiryService>().NotifyAsync, ct), cancellationToken);
        await runner.RunAsync(withFeedback, (services, ct) => DrainAsync(
            services.GetRequiredService<IIntegrationFeedbackRetentionJobWork>().PurgeExpiredAsync, ct), cancellationToken);
    }

    private async Task DrainAsync(Func<CancellationToken, Task<Result<int>>> batch, CancellationToken ct)
    {
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var result = await batch(ct);
            if (result.IsFailure)
            {
                LogFailed(logger, result.Error.Code);
                return;
            }
            if (result.Value == 0) return;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring integration maintenance failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
