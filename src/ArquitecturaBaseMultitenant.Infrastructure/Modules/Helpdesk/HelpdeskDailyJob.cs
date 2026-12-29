using System.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>La retención sigue vigente con el módulo apagado. Una lectura parcial protege los cierres vinculados.</summary>
internal sealed class HelpdeskDailyJob(IHelpdeskReconcileService reconciliation, IHelpdeskRetentionService retention) : IScheduledJob
{
    public static string Id => "helpdesk.daily";
    public static string Function => "helpdesk.requests";
    public static ResourceManager Texts => HelpdeskTexts.ResourceManager;
    public static string Cron => "40 4 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var read = await reconciliation.RunAsync(ct);
        var cleanup = await retention.RunAsync(read.IsSuccess, ct);
        var failures = (read.IsFailure ? 1 : 0) + (cleanup.IsFailure ? 1 : 0);
        return CleanupProgress.Result(failures, false, read.IsSuccess ? read.Value : null, retained: failures != 0);
    }
}
