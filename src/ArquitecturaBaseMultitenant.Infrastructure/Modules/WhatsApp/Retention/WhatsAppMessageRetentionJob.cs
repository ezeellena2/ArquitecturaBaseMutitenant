using System.Resources;
using System.Runtime.ExceptionServices;
using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Retention;

/// <summary>
/// La privacidad sigue con el canal apagado. Una vez por día vacía la copia global de la entrada vencida y el contenido vencido de
/// los chats (272): los de cada organización, también de una suspendida o cerrada, uno por vez en su propio alcance con
/// <see cref="TenantJobRunner"/> (sin un rol que saltee el aislamiento), y los del número de Plataforma. Cada lote va en su
/// transacción y toma solo filas libres (<c>SKIP LOCKED</c>). Una organización que falla no frena a las demás: antes de borrar los
/// mensajes vencidos, retiene solo los suyos por el resto de la vuelta, y el lote siguiente sigue sin ellos. Lo que la cola todavía
/// tiene que procesar conserva la entrada y su contenido, también si agotó los intentos.
/// </summary>
internal sealed partial class WhatsAppMessageRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<WhatsAppMessageRetentionJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.message-retention";

    public static string Function => "whatsapp.chats";
    public static ResourceManager Texts => WhatsAppTexts.ResourceManager;
    public static string Cron => "45 3 * * *";

    /// <summary>Los trabajos globales que vacían lo vencido lote por lote, después de purgar los mensajes.</summary>
    private static readonly Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>>[] Drains =
    [
        (retention, token) => retention.ClearExpiredTextsAsync(token),
        (retention, token) => retention.PurgeExpiredQuotaIpsAsync(token),
        (retention, token) => retention.ClearExpiredPlatformChatsAsync(token),
    ];

    internal async Task<int> RunOnceAsync(CancellationToken ct) =>
        checked((int)(await RunAsync(ct)).Affected.GetValueOrDefault());

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> dueOrganizations = [];
        ExceptionDispatchInfo? discoveryFailure = null;
        TimeProvider clock;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            clock = discovery.ServiceProvider.GetRequiredService<TimeProvider>();
            try
            {
                dueOrganizations = await discovery.ServiceProvider
                    .GetRequiredService<IWhatsAppChatRetentionRepository>()
                    .ListOrganizationIdsWithExpiredChatsAsync(clock.GetUtcNow().UtcDateTime, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // Los mensajes y los datos auxiliares no dependen de este descubrimiento: se limpian igual y la corrida falla al final.
                discoveryFailure = ExceptionDispatchInfo.Capture(exception);
            }
        }

        // Lo global y los chats de las organizaciones van en dos tandas, cada una con su tiempo. En la misma vuelta, lo global hacía un
        // lote por cada lote de todas las organizaciones: con muchas, no llegaba a borrar lo que entra en un día.
        var progress = new Progress();
        await DrainAsync(clock, [MessagesLane(progress), .. Drains.Select(drain => DrainLane(drain, progress))], progress, ct);
        LogPartial(progress);
        var chats = await PurgeChatsAsync(dueOrganizations, clock, ct);
        var cleared = progress.Cleared + chats.Cleared;
        if (cleared != 0) LogCleared(logger, cleared);
        discoveryFailure?.Throw();
        return CleanupProgress.Result(progress.Failures + chats.Failures, progress.Exhausted || chats.Exhausted, cleared,
            retained: progress.Retained > 0 || progress.HasProtected || chats.HasProtected);
    }

    /// <summary>Los chats de esas organizaciones, un lote de cada una por vuelta, hasta que no queda nada vencido o se gasta el presupuesto.</summary>
    internal async Task<int> PurgeOrganizationsAsync(IReadOnlyList<Guid> organizationIds, TimeProvider clock, CancellationToken ct) =>
        (await PurgeChatsAsync(organizationIds, clock, ct)).Cleared;

    private async Task<Progress> PurgeChatsAsync(IReadOnlyList<Guid> organizationIds, TimeProvider clock, CancellationToken ct)
    {
        var progress = new Progress();
        await DrainAsync(clock, [.. organizationIds.Select(id => OrganizationLane(id, progress))], progress, ct);
        LogPartial(progress);
        return progress;
    }

    private async Task DrainAsync(TimeProvider clock, CleanupLane[] lanes, Progress progress, CancellationToken ct)
    {
        var completed = await CleanupDrain.RunAsync(clock, lanes, ct, exception =>
        {
            progress.Failures++;
            ExceptionLog.Write(logger, nameof(WhatsAppMessageRetentionJob), exception);
        });
        progress.Exhausted |= !completed;
    }

    private void LogPartial(Progress progress)
    {
        if (progress.Exhausted || progress.Failures > 0 || progress.Retained > 0 || progress.HasProtected)
            LogPartial(logger, progress.Cleared, progress.Retained, progress.Exhausted, progress.Failures > 0, progress.HasProtected);
    }

    private sealed class Progress
    {
        public int Cleared { get; set; }
        public int Retained { get; set; }
        public int Failures { get; set; }
        public bool Exhausted { get; set; }
        public bool HasProtected { get; set; }
    }

    private CleanupLane MessagesLane(Progress progress)
    {
        var failedOrganizations = new HashSet<Guid>();
        var retained = new HashSet<Guid>();
        return async ct =>
        {
            WhatsAppExpiredMessagesPlan plan;
            await using (var planScope = scopes.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                    .PlanExpiredMessagesAsync(retained, ct);
                if (result.IsFailure)
                {
                    progress.Failures++;
                    LogFailed(logger, result.Error.Code);
                    return false;
                }

                plan = result.Value;
                progress.HasProtected |= plan.HasProtected;
            }

            if (plan.MessageIds.Count == 0) return false;
            foreach (var organization in plan.Organizations)
            {
                if (!failedOrganizations.Contains(organization.OrganizationId) && await TryConsolidateAsync(organization, ct)) continue;
                if (failedOrganizations.Add(organization.OrganizationId)) progress.Failures++;
                retained.UnionWith(organization.MessageIds);
            }

            progress.Retained = retained.Count;
            Guid[] purgeable = [.. plan.MessageIds.Where(id => !retained.Contains(id))];
            if (purgeable.Length == 0) return true;
            await using var purgeScope = scopes.CreateAsyncScope();
            var purged = await purgeScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                .PurgeExpiredMessagesAsync(purgeable, ct);
            if (purged.IsFailure)
            {
                progress.Failures++;
                LogFailed(logger, purged.Error.Code);
                return false;
            }

            progress.Cleared += purged.Value.Count;
            retained.UnionWith(purgeable.Except(purged.Value));
            progress.Retained = retained.Count;
            return true;
        };
    }

    private CleanupLane DrainLane(
        Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>> batch,
        Progress progress) =>
        async ct =>
        {
            await using var scope = scopes.CreateAsyncScope();
            return RecordBatch(await batch(scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>(), ct), progress);
        };

    private async Task<bool> TryConsolidateAsync(WhatsAppExpiredOrganizationMessages organization, CancellationToken ct)
    {
        try
        {
            await runner.RunForTenantAsync(organization.OrganizationId, async (services, token) =>
            {
                var result = await services.GetRequiredService<IWhatsAppMessageRetentionService>()
                    .ConsolidateOrganizationMessagesAsync(organization.OutboxMessageIds, token);
                if (result.IsFailure) throw new InvalidOperationException(result.Error.Code);
            }, ct);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            ExceptionLog.Write(logger, nameof(WhatsAppMessageRetentionJob), exception);
            return false;
        }
    }

    private CleanupLane OrganizationLane(Guid organizationId, Progress progress)
    {
        var prefills = new WhatsAppPrefillProgress();
        return token => runner.RunInScopeAsync(organizationId,
            (services, cancellation) => OrganizationBatchAsync(services, progress, prefills, cancellation), token);
    }

    private async Task<bool> OrganizationBatchAsync(IServiceProvider services, Progress progress, WhatsAppPrefillProgress prefills, CancellationToken ct)
    {
        var batch = await services.GetRequiredService<IWhatsAppMessageRetentionService>().ClearExpiredOrganizationChatsAsync(ct, prefills);
        progress.HasProtected |= prefills.Skipped;
        return RecordBatch(batch, progress) || batch.IsSuccess && prefills.After is not null;
    }

    private bool RecordBatch(Result<int> result, Progress progress)
    {
        if (result.IsFailure)
        {
            progress.Failures++;
            LogFailed(logger, result.Error.Code);
            return false;
        }
        progress.Cleared += result.Value;
        return result.Value > 0;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "WhatsApp retention partial. Cleared {Cleared}, retained {Retained}, budget exhausted {Exhausted}, failed {Failed}, protected {HasProtected}")]
    private static partial void LogPartial(ILogger logger, int cleared, int retained, bool exhausted, bool failed, bool hasProtected);

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp retention cleared {Count} expired items")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
