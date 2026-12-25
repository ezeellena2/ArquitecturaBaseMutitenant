using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// ADR 0062, 0076 §5 y 0077 §2 (KAN-456): una vez por día borra las invitaciones cerradas y las que vencieron sin aceptarse, con
/// el plazo cumplido, de cada organización, también de una suspendida o cerrada, descubriendo antes cuáles tienen filas elegibles y
/// entrando una por vez en su propio alcance con <see cref="TenantJobRunner"/>. Cada lote va en su transacción y una falla no frena a
/// las demás.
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
        Sweep[] sweeps = [.. tenantIds.Select(_ => new Sweep())];
        await CleanupDrain.RunAsync(clock, [.. tenantIds.Select((tenantId, index) =>
            runner.Lane(tenantId, (services, token) => PurgeBatchAsync(services, sweeps[index], token)))], ct);
        foreach (var sweep in sweeps) LogRemoved(sweep);
    }

    /// <summary>Las de la organización del scope, lote por lote hasta recorrerlas todas o gastar el presupuesto.</summary>
    internal async Task PurgeOrganizationAsync(IServiceProvider services, CancellationToken ct)
    {
        var sweep = new Sweep();
        await CleanupDrain.RunAsync(services.GetRequiredService<TimeProvider>(), [token => PurgeBatchAsync(services, sweep, token)], ct,
            exception => ExceptionLog.Write(logger, nameof(InvitationRetentionJob), exception));
        LogRemoved(sweep);
    }

    /// <summary>
    /// Primero las cerradas y después las que vencieron sin aceptarse: una cerrada se borra porque hay otra más nueva de la misma
    /// persona, que puede ser justo la vencida.
    /// </summary>
    private async Task<bool> PurgeBatchAsync(IServiceProvider services, Sweep sweep, CancellationToken ct)
    {
        var retention = services.GetRequiredService<IInvitationRetentionService>();
        var batch = sweep.ClosedDone
            ? await retention.PurgeExpiredAsync(sweep.After, ct)
            : await retention.PurgeClosedAsync(sweep.After, ct);
        if (batch.IsFailure)
        {
            LogFailed(logger, batch.Error.Code);
            return false;
        }

        sweep.Removed += batch.Value.Removed;
        sweep.After = batch.Value.Next;
        if (sweep.After is not null) return true;
        if (sweep.ClosedDone) return false;
        sweep.ClosedDone = true;
        return true;
    }

    private void LogRemoved(Sweep sweep)
    {
        if (sweep.Removed > 0) LogRemoved(logger, sweep.Removed);
    }

    /// <summary>Por dónde va el recorrido de una organización: cada lote corre en su propio scope.</summary>
    private sealed class Sweep
    {
        public bool ClosedDone { get; set; }

        public RetentionCursor? After { get; set; }

        public int Removed { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invitation retention removed {Count} invitations")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
