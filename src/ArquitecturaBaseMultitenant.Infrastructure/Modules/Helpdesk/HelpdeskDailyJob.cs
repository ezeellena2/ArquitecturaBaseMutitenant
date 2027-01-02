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
        var complete = incidents is null || await incidents.ReconcileAsync(ct);
        var cleanup = await retention.RunAsync(read.IsSuccess && complete, ct);
        // Los costos no condicionan la retención: una cuenta de IA caída no conserva pedidos de más.
        var costs = classification is null ? null : await classification.RunAsync(ct);
        var failures = (costs?.Failures ?? 0) + (read.IsFailure ? 1 : 0) + (cleanup.FailedScopes ?? 0) + (complete ? 0 : 1);
        return CleanupProgress.Result(failures, costs is { OutOfTime: true } || cleanup.Reason == JobRunReason.TimeBudgetExhausted,
            read.IsSuccess ? read.Value : null,
            retained: failures != 0 || cleanup.HasPendingWork || costs is { Pending: true });
    }
}
