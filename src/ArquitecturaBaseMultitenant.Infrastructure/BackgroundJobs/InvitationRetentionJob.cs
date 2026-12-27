using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// ADR 0062, 0076 §5 y 0077 §2 (KAN-456): una vez por día borra las invitaciones cerradas y las que vencieron sin aceptarse, con
/// el plazo cumplido, de cada organización, también de una suspendida o cerrada, descubriendo antes cuáles tienen filas elegibles y
/// entrando una por vez en su propio alcance con <see cref="TenantJobRunner"/>. Cada borrado va en su transacción y una falla no frena
/// a las demás.
/// </summary>
internal sealed partial class InvitationRetentionJob(
    IServiceScopeFactory scopes,
    TenantJobRunner runner,
    ILogger<InvitationRetentionJob> logger) : IScheduledJob
{
    public static string Id => "invitations.retention";

    public static string Function => "invitations";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "20 3 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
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
                return new(JobRunOutcome.Failed, JobRunReason.ExecutionFailed);
            }

            tenantIds = discovered.Value;
        }

        return await PurgeAsync(tenantIds, ct);
    }

    /// <summary>Las de esas organizaciones, un lote de cada una por vuelta, hasta recorrerlas todas o gastar el presupuesto.</summary>
    internal async Task<ScheduledJobResult> PurgeAsync(IReadOnlyList<Guid> tenantIds, CancellationToken ct)
    {
        TimeProvider clock;
        await using (var clockScope = scopes.CreateAsyncScope())
            clock = clockScope.ServiceProvider.GetRequiredService<TimeProvider>();
        Sweep[] sweeps = [.. tenantIds.Select(_ => new Sweep())];
        var progress = new CleanupProgress();
        var completed = await CleanupDrain.RunScheduledAsync(clock, [.. tenantIds.Select((tenantId, index) =>
            runner.Lane(tenantId, (services, token) => PurgeBatchAsync(services, sweeps[index], token), rethrow: true))],
            progress, logger, Id, ct);
        foreach (var sweep in sweeps) LogRemoved(sweep);
        progress.Failures += sweeps.Count(sweep => sweep.Failed);
        progress.Affected = sweeps.Sum(sweep => (long)sweep.Removed);
        return progress.Finish(completed);
    }

    /// <summary>
    /// Primero las cerradas y después las que vencieron sin aceptarse: una cerrada se borra porque hay otra más nueva de la misma
    /// persona, que puede ser justo la vencida. De las vencidas, un turno lee una página y cada uno de los que siguen purga una: la
    /// página espera en la corrida, así las que se conservan no se vuelven a mirar por cada una que se borra.
    /// </summary>
    private async Task<bool> PurgeBatchAsync(IServiceProvider services, Sweep sweep, CancellationToken ct)
    {
        var retention = services.GetRequiredService<IInvitationRetentionService>();
        if (!sweep.ClosedDone)
        {
            var closed = await retention.PurgeClosedAsync(sweep.After, ct);
            if (closed.IsFailure) return Stop(sweep, closed.Error);
            sweep.Removed += closed.Value.Removed;
            sweep.After = closed.Value.Next;
            sweep.ClosedDone = sweep.After is null;
            return true;
        }

        if (sweep.Expired.TryDequeue(out var expired))
        {
            var purged = await retention.PurgeExpiredAsync(expired, ct);
            if (purged.IsFailure) return Stop(sweep, purged.Error);
            if (purged.Value) sweep.Removed++;
        }
        else
        {
            var page = await retention.ListExpiredAsync(sweep.After, ct);
            if (page.IsFailure) return Stop(sweep, page.Error);
            foreach (var row in page.Value.Items) sweep.Expired.Enqueue(row);
            sweep.After = page.Value.Next;
        }

        return sweep.Expired.Count > 0 || sweep.After is not null;
    }

    private bool Stop(Sweep sweep, Error error)
    {
        sweep.Failed = true;
        LogFailed(logger, error.Code);
        return false;
    }

    private void LogRemoved(Sweep sweep)
    {
        if (sweep.Removed > 0) LogRemoved(logger, sweep.Removed);
    }

    /// <summary>Por dónde va el recorrido de una organización: cada lote corre en su propio scope.</summary>
    private sealed class Sweep
    {
        public bool Failed { get; set; }

        public bool ClosedDone { get; set; }

        public RetentionCursor? After { get; set; }

        /// <summary>Las vencidas de la última página que todavía no se purgaron.</summary>
        public Queue<ExpiredInvitationRow> Expired { get; } = new();

        public int Removed { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Invitation retention removed {Count} invitations")]
    private static partial void LogRemoved(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "Invitation retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
