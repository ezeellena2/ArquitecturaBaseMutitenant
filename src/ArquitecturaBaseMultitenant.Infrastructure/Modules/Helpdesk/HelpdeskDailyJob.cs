using System.Resources;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Scheduling;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>La retención sigue vigente con el módulo apagado. Una lectura parcial protege los cierres vinculados.</summary>
internal sealed class HelpdeskDailyJob(IHelpdeskReconcileService reconciliation, IHelpdeskRetention retention,
    IHelpdeskIncidentAutomation? incidents = null, IHelpdeskClassificationSettlement? classification = null) : IScheduledJob
{
    public static string Id => "helpdesk.daily";
    public static string Function => "helpdesk.requests";
    public static ResourceManager Texts => HelpdeskTexts.ResourceManager;
    public static string Cron => "40 4 * * *";

    public async Task<ScheduledJobResult> RunAsync(CancellationToken ct)
    {
        var read = await reconciliation.RunAsync(ct);
        var watched = incidents is null ? null : await incidents.ReconcileAsync(ct);
        // Una falla sin releer se protege sola con su marca: no demora la limpieza de los pedidos ni la de las demás.
        var cleanup = await retention.RunAsync(read.IsSuccess, ct);
        // Los costos no condicionan la retención: una cuenta de IA caída no conserva pedidos de más.
        var costs = classification is null ? null : await classification.RunAsync(ct);
        var failures = (costs?.Failures ?? 0) + (read.IsFailure ? 1 : 0) + (cleanup.FailedScopes ?? 0) + (watched?.FailedScopes ?? 0);
        var outOfTime = costs is { OutOfTime: true } || cleanup.Reason == JobRunReason.TimeBudgetExhausted
            || watched?.Reason == JobRunReason.TimeBudgetExhausted;
        return CleanupProgress.Result(failures, outOfTime, read.IsSuccess ? read.Value : null,
            retained: failures != 0 || cleanup.HasPendingWork || watched is { HasPendingWork: true } || costs is { Pending: true });
    }
}
