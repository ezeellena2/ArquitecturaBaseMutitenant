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
    private const int NoticeBatchSize = 100;
    private const int PurgeBatchSize = 1000;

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
                BatchAsync(services.GetRequiredService<IIntegrationCredentialExpiryService>().NotifyAsync, NoticeBatchSize, ct))),
            .. withFeedback.Select(id => runner.Lane(id, (services, ct) =>
                BatchAsync(services.GetRequiredService<IIntegrationFeedbackRetentionService>().PurgeExpiredAsync, PurgeBatchSize, ct))),
        ];
        await CleanupDrain.RunAsync(clock, lanes, cancellationToken);
    }

    /// <summary>Otra tanda solo después de una completa: una que no avanza, aunque haya más, queda para la noche siguiente.</summary>
    private async Task<bool> BatchAsync(Func<int, CancellationToken, Task<Result<int>>> batch, int size, CancellationToken ct)
    {
        var result = await batch(size, ct);
        if (result.IsSuccess) return result.Value >= size;
        LogFailed(logger, result.Error.Code);
        return false;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Recurring integration maintenance failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
