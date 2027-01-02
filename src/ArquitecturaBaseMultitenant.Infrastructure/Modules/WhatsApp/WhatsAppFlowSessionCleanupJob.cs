using System.Resources;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>
/// Limpia <c>ProtectedOffer</c> de las sesiones de formularios procesadas o vencidas en cada organización (E14, §6.9 y B11),
/// también en las suspendidas o cerradas, descubriendo primero cuáles tienen ofertas para limpiar (KAN-456) y entrando con
/// <see cref="TenantJobRunner"/> solo a esas, drenando por lotes cortos con <c>FOR UPDATE SKIP LOCKED</c> (KAN-417, ADR 0076 §5).
/// </summary>
internal sealed partial class WhatsAppFlowSessionCleanupJob(
    IServiceScopeFactory scopes,
    TenantJobRunner tenants,
    ILogger<WhatsAppFlowSessionCleanupJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.flow-session-cleanup";

    public static string Function => "whatsapp.forms";
    public static ResourceManager Texts => WhatsAppTexts.ResourceManager;
    public static string Cron => "50 3 * * *";
    public static IReadOnlyList<ScheduledJobMode> AllowedModes { get; } = [ScheduledJobMode.Automatic, ScheduledJobMode.Paused];

    internal async Task<int> RunOnceAsync(CancellationToken ct) =>
        checked((int)(await RunAsync(ct)).Affected.GetValueOrDefault());

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenantIds;
        TimeProvider clock;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var discovered = await discovery.ServiceProvider
                .GetRequiredService<IWhatsAppFlowReplyService>()
                .ListOrganizationsWithExpiredOffersAsync(ct);
            if (discovered.IsFailure)
            {
                LogFailed(logger, discovered.Error.Code);
                return new(JobRunOutcome.Failed, JobRunReason.ExecutionFailed);
            }

            tenantIds = discovered.Value;
            clock = discovery.ServiceProvider.GetRequiredService<TimeProvider>();
        }

        var progress = new CleanupProgress();
        var cleared = 0;
        CleanupLane Lane(Guid tenantId)
        {
            RetentionCursor? after = null;
            return tenants.Lane(tenantId, async (provider, token) =>
            {
                var batch = await provider.GetRequiredService<IWhatsAppFlowReplyService>().ClearExpiredOffersAsync(after, token);
                if (batch.IsFailure)
                {
                    LogFailed(logger, batch.Error.Code);
                    return progress.StopFailed();
                }

                cleared += batch.Value.Removed;
                after = batch.Value.Next;
                return after is not null;
            }, rethrow: true);
        }

        var completed = await CleanupDrain.RunScheduledAsync(clock, [.. tenantIds.Select(Lane)], progress, logger, Id, ct);
        if (cleared > 0) LogCleared(logger, cleared);
        return CleanupProgress.Result(progress.Failures, !completed, cleared);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp Flow session cleanup cleared {Count} expired offers.")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp Flow session cleanup failed: {Failure}.")]
    private static partial void LogFailed(ILogger logger, string failure);
}
