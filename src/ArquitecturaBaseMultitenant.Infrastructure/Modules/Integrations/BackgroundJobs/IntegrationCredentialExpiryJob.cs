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
            var feedbackWork = discovery.ServiceProvider.GetRequiredService<IIntegrationFeedbackRetentionService>();
            withFeedback = await feedbackWork.ListOrganizationIdsAsync(cancellationToken);
        }

        CleanupLane[] lanes =
        [
            .. expiring.Select(id => runner.Lane(id, (services, ct) =>
                BatchAsync(services.GetRequiredService<IIntegrationCredentialExpiryService>().NotifyAsync, ct))),
            .. withFeedback.Select(id => runner.Lane(id, (services, ct) =>
                BatchAsync(services.GetRequiredService<IIntegrationFeedbackRetentionService>().PurgeExpiredAsync, ct))),
        ];
        await CleanupDrain.RunAsync(clock, lanes, cancellationToken);
    }

    private async Task<bool> BatchAsync(Func<CancellationToken, Task<Result<int>>> batch, CancellationToken ct)
    {
        var result = await batch(ct);
        if (result.IsSuccess) return result.Value != 0;
        LogFailed(logger, result.Error.Code);
        return false;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring integration maintenance failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
