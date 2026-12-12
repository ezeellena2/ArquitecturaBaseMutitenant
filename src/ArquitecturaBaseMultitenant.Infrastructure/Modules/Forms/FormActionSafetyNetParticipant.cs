using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

/// <summary>Descubre organizaciones activas con acciones listas y reconstruye su señal durable en el alcance de cada una.</summary>
internal sealed partial class FormActionSafetyNetParticipant(
    IFormActionRepository executions,
    IEnumerable<IFormActionEffect> effects,
    QueuedMessageBacklog backlog,
    TenantJobRunner tenants,
    TimeProvider clock,
    ILogger<FormActionSafetyNetParticipant> logger) : IBackgroundSafetyNetParticipant
{
    private const int BatchSize = 100;
    private static readonly TimeSpan MinimumReadyAge = TimeSpan.FromMinutes(1);

    public async Task RunAsync(bool isStartup, CancellationToken cancellationToken)
    {
        var kinds = effects.Select(effect => effect.Kind).ToArray();
        if (kinds.Length == 0) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var cutoffUtc = isStartup ? nowUtc : nowUtc - MinimumReadyAge;
        var tenantIds = await executions.ListOrganizationsWithReadyActionsAsync(cutoffUtc, nowUtc, kinds, BatchSize, cancellationToken);
        if (tenantIds.Count == 0 || await backlog.HasWaitingAsync(FormsModule.PublicationQueue, cancellationToken))
            return;
        await tenants.RunAsync(tenantIds, async (services, ct) =>
        {
            var result = await services.GetRequiredService<IFormActionService>().EnqueueRescueAsync(cutoffUtc, BatchSize, ct);
            if (result.IsFailure) LogRescueFailed(logger, result.Error.Code);
        }, cancellationToken);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Form action safety net could not enqueue an execution: {ErrorCode}.")]
    private static partial void LogRescueFailed(ILogger logger, string errorCode);
}
