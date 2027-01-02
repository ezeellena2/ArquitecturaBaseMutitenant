using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Limpia un lote del ámbito activo. Quien la llama reparte los lotes entre organizaciones y mira el tiempo.</summary>
internal sealed class HelpdeskRetentionService(IHelpdeskRetentionRepository requests, IHelpdeskRetentionBatchService batches,
    IHelpdeskInboxService inbox, IHelpdeskIncidentProjectionRepository incidents, IHelpdeskIncidentProjectionService projection,
    TimeProvider clock, ILogger<HelpdeskRetentionService> logger) : IHelpdeskRetentionService
{
    public Task<Result<Guid?>> CleanRequestsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct) =>
        OperationLog.RunAsync<Guid?>(logger, clock, "HelpdeskRetention", async () =>
        {
            var due = await requests.DueAsync(window, after, take, ct);
            if (due.Length == 0) return Result.Success<Guid?>(null);
            var withdrawn = await batches.WithdrawAsync(due, window.Reconciled, ct);
            if (withdrawn.IsFailure) return withdrawn.Error;
            if (withdrawn.Value.Length != 0)
            {
                var deleted = await batches.DeleteAsync(withdrawn.Value, window.Reconciled, ct);
                if (deleted.IsFailure) return deleted.Error;
                // Si cambió el plazo o se reabrió entre ambos pasos, vuelve a la bandeja con su versión actual.
                foreach (var id in withdrawn.Value.Except(deleted.Value))
                {
                    var published = await inbox.PublishAsync(id, ct);
                    if (published.IsFailure) return published.Error;
                }
            }
            return Result.Success<Guid?>(due.Length < take ? null : due[^1]);
        });

    public Task<Result<Guid?>> CleanIncidentsAsync(HelpdeskRetentionWindow window, Guid after, int take, CancellationToken ct) =>
        OperationLog.RunAsync<Guid?>(logger, clock, "HelpdeskIncidentRetention", async () =>
        {
            var due = await incidents.DueAsync(window, after, take, ct);
            foreach (var row in due)
            {
                var result = await projection.ProjectAsync(row.Key, true, window.Reconciled, ct);
                if (result.IsFailure) return result.Error;
                if (result.Value is not { } work) continue;
                var confirmed = await projection.ConfirmAsync(work, ct);
                if (confirmed.IsFailure) return confirmed.Error;
            }
            return Result.Success<Guid?>(due.Length < take ? null : due[^1].Id);
        });
}
