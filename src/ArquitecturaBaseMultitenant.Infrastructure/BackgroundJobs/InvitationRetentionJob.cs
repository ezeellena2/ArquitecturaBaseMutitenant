using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// ADR 0062, 0076 §5 y 0077 §2 (KAN-456): una vez por día borra las invitaciones cerradas vencidas de plazo de cada
/// organización, también de una suspendida o cerrada, descubriendo antes cuáles tienen filas elegibles y entrando una por
/// vez en su propio alcance con <see cref="TenantJobRunner"/>. Cada lote va en su transacción y una falla no frena a las demás.
/// </summary>
internal sealed partial class InvitationRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<InvitationRetentionJob> logger) : IScheduledJob
{
    public static string Id => "invitations.retention";

    public static string Cron => "20 3 * * *";

    public async Task RunAsync(CancellationToken ct)
    {
        IReadOnlyList<Guid> tenantIds;
        await using (var discovery = scopes.CreateAsyncScope())
        {
            var discovered = await discovery.ServiceProvider
                .GetRequiredService<IInvitationRetentionService>()
                .ListOrganizationsWithExpiredClosedAsync(ct);
            if (discovered.IsFailure)
            {
                LogFailed(logger, discovered.Error.Code);
                return;
            }

            tenantIds = discovered.Value;
        }

        TimeProvider clock;
        await using (var clockScope = scopes.CreateAsyncScope())
            clock = clockScope.ServiceProvider.GetRequiredService<TimeProvider>();
        var removed = new Dictionary<Guid, int>();
        await CleanupDrain.RunAsync(clock, [.. tenantIds.Select(tenantId =>
        {
            RetentionCursor? after = null;
            return runner.Lane(tenantId, async (services, token) =>
            {
                var (count, next) = await PurgeBatchAsync(services, after, token);
                after = next;
                if (count > 0) removed[tenantId] = removed.GetValueOrDefault(tenantId) + count;
                return next is not null;
            });
        })], ct);
        foreach (var total in removed.Values) LogRemoved(logger, total);
    }

    /// <summary>Las de la organización del scope, lote por lote hasta recorrerlas todas o gastar el presupuesto.</summary>
    internal async Task PurgeOrganizationAsync(IServiceProvider services, CancellationToken ct)
    {
        var total = 0;
        RetentionCursor? after = null;
        CleanupLane lane = async token =>
        {
            var (count, next) = await PurgeBatchAsync(services, after, token);
            after = next;
            total += count;
            return next is not null;
        };
        await CleanupDrain.RunAsync(services.GetRequiredService<TimeProvider>(), [lane], ct, exception => ExceptionLog.Write(logger, nameof(InvitationRetentionJob), exception));
        if (total > 0) LogRemoved(logger, total);
    }

    private async Task<(int Removed, RetentionCursor? Next)> PurgeBatchAsync(IServiceProvider services, RetentionCursor? after,
        CancellationToken ct)
    {
        var batch = await services.GetRequiredService<IInvitationRetentionService>().PurgeClosedAsync(after, ct);
        if (batch.IsSuccess) return (batch.Value.Removed, batch.Value.Next);
        LogFailed(logger, batch.Error.Code);
        return (0, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invitation retention removed {Count} closed invitations")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
