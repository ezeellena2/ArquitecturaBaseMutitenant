using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>
/// Una búsqueda por instalación. Cada página válida anota solo diferencias. Una interrupción conserva lo
/// anotado e impide limpiar cierres vinculados hasta haber completado una pasada desde el principio.
/// </summary>
internal sealed class HelpdeskReconcileService(HelpdeskTicketIssuer tickets, IHelpdeskSyncRepository repository,
    IHelpdeskWebhookService webhook, HelpdeskAvailability availability, TimeProvider clock,
    ILogger<HelpdeskReconcileService> logger, IHelpdeskIncidentAutomation? incidents = null) : IHelpdeskReconcileService
{
    public Task<Result<int>> RunAsync(CancellationToken ct) =>
        OperationLog.RunAsync<int>(logger, clock, "ReconcileHelpdesk", async () =>
        {
            if (!await repository.HasLinksAsync(ct)) return Result.Success(0);
            if (!availability.IsEnabled) return Incomplete;
            var scheduled = 0;
            var tokens = new HashSet<string>(StringComparer.Ordinal);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var fromUtc = clock.GetUtcNow().UtcDateTime.AddDays(-35);
            HelpdeskTicketChange? last = null;
            string? cursor = null;
            do
            {
                ct.ThrowIfCancellationRequested();
                var page = await tickets.ChangesAsync(cursor, ct);
                if (page.Outcome != HelpdeskTicketOutcome.Linked) return Incomplete;
                cursor = page.NextPageToken;
                if (cursor is not null && (page.Items.Count == 0 || string.IsNullOrWhiteSpace(cursor) || !tokens.Add(cursor)))
                    return Incomplete;
                if (page.Items.Count == 0) break;

                var nowUtc = clock.GetUtcNow().UtcDateTime;
                foreach (var item in page.Items)
                {
                    if (!IsValidChange(item, fromUtc, nowUtc) || !seen.Add(item.JiraId)
                        || last is not null && !Follows(last, item)) return Incomplete;
                    last = item;
                }

                if (incidents is not null)
                {
                    var reported = await incidents.ReportAsync(page.Items, ct);
                    if (reported.IsFailure) return reported.Error;
                }
                var links = await repository.ListLinksAsync([.. page.Items.Select(change => change.JiraId)], ct);
                var linked = links.ToDictionary(link => link.JiraId, StringComparer.Ordinal);
                foreach (var change in page.Items)
                {
                    if (!linked.TryGetValue(change.JiraId, out var link)) continue;
                    if (change.Target.IsValid && link.Target != change.Target) return Incomplete;
                    // Si al ticket vinculado le quitaron las etiquetas, la relectura deja solo ese pedido para revisar.
                    if (change.UpdatedAtUtc <= link.UpdatedAtUtc) continue;
                    var result = await webhook.ScheduleRefreshAsync(change with { Target = link.Target }, ct);
                    if (result.IsFailure) return result.Error;
                    if (result.Value) scheduled++;
                }
            } while (cursor is not null);
            return Result.Success(scheduled);
        });

    // La consulta usa updated e id numérico ascendentes. Los ids llegan como texto y pueden superar un entero local.
    private static bool IsValidChange(HelpdeskTicketChange item, DateTime fromUtc, DateTime nowUtc) =>
        !string.IsNullOrEmpty(item.JiraId) && item.JiraId.All(char.IsAsciiDigit)
        && item.UpdatedAtUtc.Kind == DateTimeKind.Utc && item.UpdatedAtUtc >= fromUtc && item.UpdatedAtUtc <= nowUtc;

    private static bool Follows(HelpdeskTicketChange previous, HelpdeskTicketChange current) =>
        current.UpdatedAtUtc > previous.UpdatedAtUtc || current.UpdatedAtUtc == previous.UpdatedAtUtc
        && (current.JiraId.Length > previous.JiraId.Length || current.JiraId.Length == previous.JiraId.Length
            && string.CompareOrdinal(current.JiraId, previous.JiraId) > 0);

    private static Error Incomplete => Error.ServiceUnavailable("Http.ServiceUnavailable", "Support reconciliation is incomplete.");
}
