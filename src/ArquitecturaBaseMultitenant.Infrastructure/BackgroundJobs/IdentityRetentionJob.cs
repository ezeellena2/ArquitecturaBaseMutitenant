using System.Resources;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;

/// <summary>
/// ADR 0062 y 0076 §5: una vez por día borra los códigos de ingreso, los ingresos y las sesiones de OpenIddict vencidos de
/// plazo, los contadores de los topes de mensajes que ya salieron de su ventana (ADR 0063), los cierres de sesión del
/// navegador cuya última cookie venció (KAN-739) y los comprobantes vencidos para cancelar una baja, en el scope global, sin una
/// organización. Cada lote o tramo va en su scope y su transacción, hasta que no queda nada. Un error deja solo su tipo en
/// el log, y la corrida siguiente sigue desde donde quedó.
/// </summary>
internal sealed partial class IdentityRetentionJob(
    IServiceScopeFactory scopes,
    ILogger<IdentityRetentionJob> logger) : IScheduledJob
{
    public static string Id => "identity.retention";

    public static string Function => "accounts";
    public static ResourceManager Texts => WorkTexts.ResourceManager;
    public static string Cron => "10 3 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var progress = new CleanupProgress();
        var codes = new Tally("login codes");
        var audits = new Tally("sign-ins");
        var tokens = new Tally("OpenIddict tokens");
        var authorizations = new Tally("OpenIddict authorizations");
        var buckets = new Tally("message quota counters");
        var closedSessions = new Tally("closed browser sessions");
        var cancelTickets = new Tally("deletion cancel tickets");
        RetentionCursor? afterAudit = null;
        DateTime? from = null;

        // Un carril por clase de dato: una purga que falla no frena a las otras y ninguna gasta sola el presupuesto.
        CleanupLane[] lanes =
        [
            Batches(progress, codes, (service, token) => service.PurgeLoginCodesAsync(token)),
            async token =>
            {
                var batch = await InScopeAsync(service => service.PurgeLoginAuditsAsync(afterAudit, token));
                if (batch.IsFailure) return Fail(progress, batch.Error.Code);
                audits.Total += batch.Value.Removed;
                afterAudit = batch.Value.Next;
                return afterAudit is not null;
            },
            async token =>
            {
                var tranche = await InScopeAsync(service => service.PruneSessionsAsync(from, token));
                if (tranche.IsFailure) return Fail(progress, tranche.Error.Code);
                tokens.Total += tranche.Value.Tokens;
                authorizations.Total += tranche.Value.Authorizations;
                from = tranche.Value.NextFromUtc;
                return from is not null;
            },
            Batches(progress, buckets, (service, token) => service.PurgeMessageQuotaBucketsAsync(token)),
            Batches(progress, closedSessions, (service, token) => service.PurgeClosedBrowserSessionsAsync(token)),
            Batches(progress, cancelTickets, (service, token) => service.PurgeCancelTicketsAsync(token)),
        ];

        TimeProvider clock;
        await using (var scope = scopes.CreateAsyncScope())
            clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
        var completed = await CleanupDrain.RunScheduledAsync(clock, lanes, progress, logger, Id, ct);
        Tally[] totals = [codes, audits, tokens, authorizations, buckets, closedSessions, cancelTickets];
        foreach (var tally in totals)
            if (tally.Total > 0) LogRemoved(logger, tally.Total, tally.Kind);
        progress.Affected = totals.Sum(tally => tally.Total);
        return progress.Finish(completed);
    }

    /// <summary>El carril de una purga por lotes: pide uno por vuelta hasta que no encuentra nada.</summary>
    private CleanupLane Batches(CleanupProgress progress, Tally tally,
        Func<IIdentityRetentionService, CancellationToken, Task<Result<int>>> purge) => async token =>
    {
        var removed = await InScopeAsync(service => purge(service, token));
        if (removed.IsFailure) return Fail(progress, removed.Error.Code);
        tally.Total += removed.Value;
        return removed.Value != 0;
    };

    private bool Fail(CleanupProgress progress, string failure)
    {
        LogFailed(logger, failure);
        return progress.StopFailed();
    }

    private sealed class Tally(string kind)
    {
        public string Kind { get; } = kind;
        public long Total { get; set; }
    }

    // Un lote o un tramo, cada uno en su scope y su transacción.
    private async Task<Result<T>> InScopeAsync<T>(Func<IIdentityRetentionService, Task<Result<T>>> step)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await step(scope.ServiceProvider.GetRequiredService<IIdentityRetentionService>());
    }

    // Cuántas filas, nunca cuáles.
    [LoggerMessage(Level = LogLevel.Information, Message = "Identity retention removed {Count} {Kind}")]
    private static partial void LogRemoved(ILogger logger, long count, string kind);

    [LoggerMessage(Level = LogLevel.Error, Message = "Identity retention failed: {Failure}")]
    private static partial void LogFailed(ILogger logger, string failure);
}
