using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Agrupa la falla dentro de la transacción del llamador sin exponer el diagnóstico en el resultado.</summary>
internal sealed class HelpdeskFailureWriter(IHelpdeskFailureRepository repository, TimeProvider clock)
{
    internal async Task<HelpdeskFailureAction> ApplyAsync(HelpdeskFailure failure, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (failure.OccurredAtUtc.Kind != DateTimeKind.Utc || failure.Key.OrganizationId == Guid.Empty
            || string.IsNullOrWhiteSpace(failure.Key.Fingerprint))
            return HelpdeskFailureAction.Reject;

        // La cola puede cruzar la medianoche. El cupo corresponde al día de la captura en UTC.
        var day = DateOnly.FromDateTime(failure.OccurredAtUtc);
        var (quota, existing) = await repository.LockAsync(failure.Key, day, ct);
        ct.ThrowIfCancellationRequested();
        if (quota is null) return HelpdeskFailureAction.Reject;

        var decision = HelpdeskFailurePolicy.Decide(failure, quota, existing);
        if (decision.Action is HelpdeskFailureAction.Reject or HelpdeskFailureAction.QuotaExceeded)
            return decision.Action;

        var incident = existing is null
            ? new HelpdeskFailureIncident(failure.Key, decision.Occurrences, null, null, null)
            : existing with
            {
                Occurrences = decision.Occurrences,
                ReopenedResolution = decision.ReopenResolution ?? existing.ReopenedResolution,
            };

        repository.Stage(new(decision.Action, incident, failure.OccurredAtUtc, clock.GetUtcNow().UtcDateTime,
            existing is null ? quota with { Created = quota.Created + 1 } : null,
            existing is null ? new(failure.Category, failure.EventId, failure.ExceptionType) : null));
        return decision.Action;
    }
}
