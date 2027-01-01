using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Entra solo en organizaciones con vencimientos. La limpieza no depende de la habilitación del módulo.</summary>
internal sealed class HelpdeskRetentionService(IHelpdeskSettingsReader settings, IHelpdeskRetentionRepository requests,
    IHelpdeskRetentionBatchService batches, IHelpdeskInboxService inbox, ITenantScope scope, ITenantAvailability availability, TimeProvider clock,
    ILogger<HelpdeskRetentionService> logger, IHelpdeskIncidentProjectionRepository incidents,
    IHelpdeskIncidentProjectionService projection) : IHelpdeskRetentionService
{
    private const int PageSize = 50;

    public Task<Result> RunAsync(bool reconciled, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskRetention", async () =>
        {
            var now = clock.GetUtcNow().UtcDateTime;
            while (true)
            {
                var expired = await batches.DeleteChatStepsAsync(now, PageSize, ct);
                if (expired.IsFailure) return expired.Error;
                if (expired.Value < PageSize) break;
            }
            var videos = await CleanVideosAsync(now - HelpdeskVideoGrant.Retention, ct);
            if (videos.IsFailure) return videos;
            var window = HelpdeskRetentionWindow.From(await settings.FindAsync(ct), clock.GetUtcNow().UtcDateTime, reconciled);
            var after = Guid.Empty;
            while (true)
            {
                var tenants = await requests.OrganizationsAsync(window, after, PageSize, ct);
                foreach (var tenantId in tenants)
                {
                    if ((await availability.GetAsync(tenantId, ct)).Rejection is not null) continue;
                    using var organization = scope.Enter(tenantId);
                    var cleaned = await ProcessAsync(window, ct);
                    if (cleaned.IsFailure) return cleaned;
                }
                if (tenants.Length < PageSize) return await MaintainIncidentsAsync(window, ct);
                after = tenants[^1];
            }
        });

    private async Task<Result> CleanVideosAsync(DateTime cutoffUtc, CancellationToken ct)
    {
        var after = Guid.Empty;
        while (true)
        {
            var owners = await batches.VideoOwnersAsync(cutoffUtc, after, PageSize, ct);
            if (owners.IsFailure) return owners.Error;
            foreach (var tenantId in owners.Value)
            {
                if ((await availability.GetAsync(tenantId, ct)).Rejection is not null) continue;
                using var organization = scope.Enter(tenantId);
                while (true)
                {
                    var cleaned = await batches.DeleteVideosAsync(cutoffUtc, PageSize, ct);
                    if (cleaned.IsFailure) return cleaned.Error;
                    if (cleaned.Value < PageSize) break;
                }
            }
            if (owners.Value.Length < PageSize) return Result.Success();
            after = owners.Value[^1];
        }
    }

    private async Task<Result> MaintainIncidentsAsync(HelpdeskRetentionWindow window, CancellationToken ct)
    {
        var after = Guid.Empty;
        while (true)
        {
            var batch = await incidents.DueAsync(window, after, PageSize, ct);
            foreach (var row in batch)
            {
                var id = row.Key.OrganizationId;
                if (id.HasValue && (await availability.GetAsync(id.Value, ct)).Rejection is not null) continue;
                using var organization = id.HasValue ? scope.Enter(id.Value) : null;
                var result = await projection.ProjectAsync(row.Key, true, window.Reconciled, ct);
                if (result.IsFailure) return result.Error;
                if (result.Value is not { } work) continue;
                var confirmed = await projection.ConfirmAsync(work, ct);
                if (confirmed.IsFailure) return confirmed.Error;
            }
            if (batch.Length < PageSize) return Result.Success();
            after = batch[^1].Id;
        }
    }

    private async Task<Result> ProcessAsync(HelpdeskRetentionWindow window, CancellationToken ct)
    {
        var after = Guid.Empty;
        while (true)
        {
            var due = await requests.DueAsync(window, after, PageSize, ct);
            if (due.Length == 0) return Result.Success();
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
                    if (published.IsFailure) return published;
                }
            }
            if (due.Length < PageSize) return Result.Success();
            after = due[^1];
        }
    }
}
