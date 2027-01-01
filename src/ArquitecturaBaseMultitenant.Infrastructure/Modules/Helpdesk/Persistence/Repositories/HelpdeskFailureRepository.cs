using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Serializa el primer ingreso por día y ámbito, también antes de que exista el incidente.</summary>
internal sealed class HelpdeskFailureRepository(ApplicationDbContext db, ITenantContext tenant) : IHelpdeskFailureRepository
{
    public async Task<(HelpdeskFailureQuota? Quota, HelpdeskFailureIncident? Incident)> LockAsync(
        HelpdeskFailureKey key, DateOnly day, CancellationToken ct)
    {
        db.RequireTransaction();
        if (tenant.TenantId != key.OrganizationId || key.OrganizationId == Guid.Empty) return (null, null);
        var start = day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = start.AddDays(1);
        await db.AcquireAdvisoryLocksAsync([FormattableString.Invariant($"helpdesk:daily:{key.OrganizationId:N}:{day:yyyyMMdd}")], ct);
        await db.AcquireAdvisoryLocksAsync([HelpdeskIncidentLocks.For(key)], ct);
        var limit = await db.Set<HelpdeskSettings>().AsNoTracking().Where(x => x.Id == HelpdeskSettings.SingletonId)
            .Select(x => (int?)x.DailyIncidentLimit).SingleOrDefaultAsync(ct) ?? HelpdeskSettingsLimits.DefaultDailyIncidentLimit;
        var rows = db.Set<HelpdeskIncident>().Where(x => x.OrganizationId == key.OrganizationId);
        var used = await rows.CountAsync(x => x.OccurredAtUtc >= start && x.OccurredAtUtc < end, ct);
        var current = await rows.SingleOrDefaultAsync(x => x.Fingerprint == key.Fingerprint, ct);
        return (new(key.OrganizationId, day, used, limit), current is null ? null :
            new(key, current.Occurrences, current.ClosedAtUtc, current.Resolution, current.ReopenedResolution));
    }

    public void Stage(HelpdeskFailureWrite change)
    {
        db.RequireTransaction();
        var key = change.Incident.Key;
        if (tenant.TenantId != key.OrganizationId) throw new InvalidOperationException("Incident scope changed.");
        if (change.Action == HelpdeskFailureAction.Create && change.Diagnosis is { } diagnosis)
        {
            db.Add(HelpdeskIncident.Create(key.OrganizationId, key.Fingerprint, change.OccurredAtUtc, change.RecordedAtUtc,
                diagnosis.Category, diagnosis.EventId, diagnosis.ExceptionType));
            return;
        }

        var row = db.Set<HelpdeskIncident>().Local.Single(x => x.OrganizationId == key.OrganizationId && x.Fingerprint == key.Fingerprint);
        row.Repeat(change.OccurredAtUtc, change.RecordedAtUtc,
            change.Action == HelpdeskFailureAction.Reopen ? change.Incident.ReopenedResolution : null);
    }
}
