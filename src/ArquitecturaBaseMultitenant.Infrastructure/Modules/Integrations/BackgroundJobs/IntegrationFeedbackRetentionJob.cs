using System.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.BackgroundJobs;

/// <summary>
/// Borra una vez por día los comentarios de integraciones que pasaron el plazo de Plataforma, también donde el módulo está apagado. El aviso
/// de una credencial por vencer no depende de esta pasada: sale a su hora (trabajo 10).
/// </summary>
internal sealed partial class IntegrationFeedbackRetentionJob(IServiceScopeFactory scopes, TenantJobRunner runner,
    TimeProvider clock, ILogger<IntegrationFeedbackRetentionJob> logger) : IScheduledJob
{
    private const int BatchSize = 1000;

    public static string Id => "integrations.feedback-retention";

    public static string Function => "integrations";
    public static ResourceManager Texts => IntegrationsTexts.ResourceManager;
    public static string Cron => "30 3 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<Guid> organizationIds;
        await using (var discovery = scopes.CreateAsyncScope())
            organizationIds = await discovery.ServiceProvider.GetRequiredService<IIntegrationFeedbackRetentionService>()
                .ListOrganizationIdsAsync(cancellationToken);

        var progress = new CleanupProgress();
        var completed = await CleanupDrain.RunScheduledAsync(clock, [.. organizationIds.Select(id => runner.Lane(id, async (services, ct) =>
        {
            var purged = await services.GetRequiredService<IIntegrationFeedbackRetentionService>().PurgeExpiredAsync(BatchSize, ct);
            // Otra tanda solo después de una completa: una que no avanza, aunque haya más, queda para la noche siguiente.
            if (purged.IsSuccess)
            {
                progress.Affected += purged.Value;
                return purged.Value >= BatchSize;
            }
            LogFailed(logger, purged.Error.Code);
            return progress.StopFailed();
        }, rethrow: true))], progress, logger, Id, cancellationToken);
        return progress.Finish(completed);
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Integration feedback cleanup failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
