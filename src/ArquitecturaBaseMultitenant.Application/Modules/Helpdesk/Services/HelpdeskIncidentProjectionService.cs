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
    public Task<Result<HelpdeskIncidentWorkRow?>> ProjectAsync(HelpdeskFailureKey key, bool cleanup, bool reconciled, CancellationToken ct) =>
        OperationLog.RunAsync<HelpdeskIncidentWorkRow?>(logger, clock, "HelpdeskIncidentProject", () =>
            unit.ExecuteInTransactionAsync<Result<HelpdeskIncidentWorkRow?>>(async token =>
            {
                var source = await repository.LockAsync(key, false, token);
                if (source is null) return Result.Success<HelpdeskIncidentWorkRow?>(null);
                var withdraw = cleanup && await DueAsync(key, source, reconciled, token);
                if (!withdraw && !source.SummaryPending) return Result.Success<HelpdeskIncidentWorkRow?>(null);
                if (source.OrganizationId.HasValue) await repository.ProjectAsync(source, withdraw, token);
                return new HelpdeskIncidentWorkRow(source.Id, key, source.Occurrences, source.LastChangedAtUtc, withdraw)
                { Status = source.Status, Reconciled = reconciled };
            }, CommitPolicy.OnSuccess, ct));

    public Task<Result> ConfirmAsync(HelpdeskIncidentWorkRow expected, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskIncidentConfirm", () =>
            unit.ExecuteInTransactionAsync(async token =>
            {
                var source = await repository.LockAsync(expected.Key, true, token);
                if (source is null || source.Id != expected.Id) return Result.Success();
                var same = source.Occurrences == expected.Occurrences && source.LastChangedAtUtc == expected.LastChangedAtUtc
                    && source.Status == expected.Status;
                if (expected.Withdraw)
                {
                    if (same && await DueAsync(expected.Key, source, expected.Reconciled, token)) repository.Remove(source);
                    else source.RequirePublication();
                }
                else if (same) source.MarkPublished();
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct));

    private async Task<bool> DueAsync(HelpdeskFailureKey key, HelpdeskIncident source, bool reconciled, CancellationToken ct)
    {
        var window = HelpdeskRetentionWindow.From(await settings.FindAsync(ct), clock.GetUtcNow().UtcDateTime, reconciled);
        var current = new HelpdeskFailureRetentionRow(new(source.OrganizationId, source.Fingerprint),
            source.LastChangedAtUtc, source.ClosedAtUtc, source.JiraId is not null,
            source.UnverifiedSinceUtc.HasValue || source.PendingMessageId.HasValue);
        return HelpdeskFailureRetentionPolicy.Due(key, current, window);
    }
}
