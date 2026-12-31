using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Decide sobre una lectura de incidencia y cupo por ámbito sin almacenar contadores en la réplica.</summary>
internal static class HelpdeskFailurePolicy
{
    internal static HelpdeskFailureDecision Decide(HelpdeskFailure failure, HelpdeskFailureQuota quota,
        HelpdeskFailureIncident? existing)
    {
        if (failure.Key.OrganizationId == Guid.Empty || string.IsNullOrWhiteSpace(failure.Key.Fingerprint)
            || failure.OccurredAtUtc.Kind != DateTimeKind.Utc || quota.OrganizationId != failure.Key.OrganizationId
            || quota.Day != DateOnly.FromDateTime(failure.OccurredAtUtc) || quota.Created < 0 || quota.Limit < 0)
            return new(HelpdeskFailureAction.Reject, 0);

        if (existing is null)
            return quota.Created >= quota.Limit
                ? new(HelpdeskFailureAction.QuotaExceeded, 0)
                : new(HelpdeskFailureAction.Create, 1);

        if (existing.Key != failure.Key || existing.Occurrences is < 1 or long.MaxValue)
            return new(HelpdeskFailureAction.Reject, 0);

        var count = existing.Occurrences + 1;
        if (existing.Resolution is { } resolution && resolution != Guid.Empty
            && existing.ReopenedResolution != resolution && existing.ClosedAtUtc is { Kind: DateTimeKind.Utc } closed
            && failure.OccurredAtUtc > closed)
            return new(HelpdeskFailureAction.Reopen, count, resolution);

        return new(HelpdeskFailureAction.Count, count);
    }
}
