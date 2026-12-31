using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Una interrupción entre pasos conserva la obligación central para la tarea diaria.</summary>
internal sealed class HelpdeskIncidentProjectionService(IHelpdeskIncidentProjectionRepository repository,
    IHelpdeskSettingsReader settings, IUnitOfWork unit, TimeProvider clock, ILogger<HelpdeskIncidentProjectionService> logger)
    : IHelpdeskIncidentProjectionService
{
    public Task<Result<HelpdeskIncidentWorkRow?>> ProjectAsync(HelpdeskFailureKey key, bool cleanup, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentWorkRow?>(logger, clock, "HelpdeskIncidentProject", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskIncidentWorkRow?>>(async token =>
            {
                var source = await repository.LockAsync(key, false, token);
                if (source is null) return Result.Success<HelpdeskIncidentWorkRow?>(null);
                var withdraw = cleanup && await DueAsync(key, source, token);
                if (!withdraw && !source.SummaryPending) return Result.Success<HelpdeskIncidentWorkRow?>(null);
                if (source.OrganizationId.HasValue) await repository.ProjectAsync(source, withdraw, token);
                return new HelpdeskIncidentWorkRow(source.Id, key, source.Occurrences, source.LastChangedAtUtc, withdraw);
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ConfirmAsync(HelpdeskIncidentWorkRow expected, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskIncidentConfirm", () =>
            unit.ExecuteInTransactionAsync(async token =>
            {
                var source = await repository.LockAsync(expected.Key, true, token);
                if (source is null || source.Id != expected.Id) return Result.Success();
                var same = source.Occurrences == expected.Occurrences && source.LastChangedAtUtc == expected.LastChangedAtUtc;
                if (expected.Withdraw)
                {
                    if (same && await DueAsync(expected.Key, source, token)) repository.Remove(source);
                    else source.RequirePublication();
                }
                else if (same) source.MarkPublished();
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    private async Task<bool> DueAsync(HelpdeskFailureKey key, HelpdeskIncident source, CancellationToken ct)
    {
        var window = HelpdeskRetentionWindow.From(await settings.FindAsync(ct), clock.GetUtcNow().UtcDateTime, false);
        // Estos incidentes técnicos no tienen un vínculo con Jira ni una entrega externa pendiente.
        var current = new HelpdeskFailureRetentionRow(new(source.OrganizationId, source.Fingerprint),
            source.LastChangedAtUtc, source.ClosedAtUtc, Linked: false, Pending: false);
        return HelpdeskFailureRetentionPolicy.Due(key, current, window);
    }
}
