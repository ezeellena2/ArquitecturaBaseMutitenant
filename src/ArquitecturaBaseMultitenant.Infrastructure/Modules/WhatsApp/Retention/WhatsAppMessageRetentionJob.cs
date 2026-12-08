using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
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
/// tiene que procesar no se borra: pierde el texto (KAN-416, ADR 0076 §5).
/// </summary>
internal sealed partial class WhatsAppMessageRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<WhatsAppMessageRetentionJob> logger) : IScheduledJob
{
    public static string Id => "whatsapp.message-retention";

    public static string Cron => "45 3 * * *";

    /// <summary>Los trabajos globales que vacían lo vencido lote por lote, después de purgar los mensajes.</summary>
    private static readonly Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>>[] Drains =
    [
        (retention, token) => retention.ClearExpiredTextsAsync(token),
        (retention, token) => retention.PurgeExpiredQuotaIpsAsync(token),
        (retention, token) => retention.ClearExpiredPlatformChatsAsync(token),
    ];

    public Task RunAsync(CancellationToken ct) => RunOnceAsync(ct);

    internal async Task<int> RunOnceAsync(CancellationToken ct)
    {
        var (total, _) = await PurgeMessagesAsync(ct);
        foreach (var drain in Drains)
        {
            var (cleared, _) = await DrainAsync(drain, ct);
            total += cleared;
        }

        IReadOnlyList<Guid> dueOrganizations;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var nowUtc = discovery.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            dueOrganizations = await discovery.ServiceProvider
                .GetRequiredService<IWhatsAppChatRetentionRepository>()
                .ListOrganizationIdsWithExpiredChatsAsync(nowUtc, ct);
        }

        var organizations = 0;
        await runner.RunAsync(dueOrganizations, async (services, token) => organizations += await PurgeOrganizationAsync(services, token), ct);
        total += organizations;
        if (total != 0) LogCleared(logger, total);
        return total;
    }

    private async Task<(int Total, bool Completed)> PurgeMessagesAsync(CancellationToken ct)
    {
        var total = 0;
        var failedOrganizations = new HashSet<Guid>();
        var retained = new HashSet<Guid>();
        while (!ct.IsCancellationRequested)
        {
            WhatsAppExpiredMessagesPlan plan;
            await using (var planScope = scopes.CreateAsyncScope())
            {
                var result = await planScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                    .PlanExpiredMessagesAsync(retained, ct);
                if (result.IsFailure)
                {
                    LogFailed(logger, result.Error.Code);
                    return (total, false);
                }

                plan = result.Value;
            }

            if (plan.MessageIds.Count == 0) break;
            foreach (var organization in plan.Organizations)
            {
                if (!failedOrganizations.Contains(organization.OrganizationId) && await TryConsolidateAsync(organization, ct)) continue;
                failedOrganizations.Add(organization.OrganizationId);
                retained.UnionWith(organization.MessageIds);
            }

            Guid[] purgeable = [.. plan.MessageIds.Where(id => !retained.Contains(id))];
            if (purgeable.Length == 0) continue;
            await using var purgeScope = scopes.CreateAsyncScope();
            var purged = await purgeScope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>()
                .PurgeExpiredMessagesAsync(purgeable, ct);
            if (purged.IsFailure)
            {
                LogFailed(logger, purged.Error.Code);
                return (total, false);
            }

            total += purged.Value.Count;
            retained.UnionWith(purgeable.Except(purged.Value));
        }

        return (total, true);
    }

    private async Task<(int Total, bool Completed)> DrainAsync(
        Func<IWhatsAppMessageRetentionService, CancellationToken, Task<Result<int>>> batch,
        CancellationToken ct)
    {
        var total = 0;
        while (!ct.IsCancellationRequested)
        {
            await using var scope = scopes.CreateAsyncScope();
            if (await BatchAsync(batch(scope.ServiceProvider.GetRequiredService<IWhatsAppMessageRetentionService>(), ct)) is not { } cleared)
                return (total, false);
            if (cleared == 0) break;
            total += cleared;
        }

        return (total, true);
    }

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

    /// <summary>Los chats de la organización del scope, lote por lote hasta que no queda nada vencido.</summary>
    internal async Task<int> PurgeOrganizationAsync(IServiceProvider services, CancellationToken ct)
    {
        var total = 0;
        try
        {
            var retention = services.GetRequiredService<IWhatsAppMessageRetentionService>();
            while (!ct.IsCancellationRequested && await BatchAsync(retention.ClearExpiredOrganizationChatsAsync(ct)) is > 0 and var cleared)
                total += cleared;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception exception) { ExceptionLog.Write(logger, nameof(WhatsAppMessageRetentionJob), exception); }
        return total;
    }

    private async Task<int?> BatchAsync(Task<Result<int>> batch)
    {
        var result = await batch;
        if (result.IsSuccess) return result.Value;
        LogFailed(logger, result.Error.Code);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WhatsApp retention cleared {Count} expired items")]
    private static partial void LogCleared(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "WhatsApp retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
