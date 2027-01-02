using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Platform;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Platform;

/// <summary>Deja el evento de una acción sobre trabajos o casos en la misma transacción que la acción, y devuelve su identificador.</summary>
internal sealed class PlatformWorkAuditWriter(ICurrentUser currentUser, ISecurityEventRepository events, TimeProvider clock,
    IRequestInfo requestInfo)
{
    internal Guid OperatorId => currentUser.Access == Access.Platform && currentUser.UserId is { } id
        ? id : throw Invariant.Broken("An authenticated platform operator is required.");

    internal SecurityEvent Record(SecurityEventType type, string reason, SecurityEventChanges changes, Guid? tenantId = null)
    {
        var ev = SecurityEvent.ForPlatformWork(type, OperatorId, tenantId, reason, clock.GetUtcNow().UtcDateTime)
            .WithEvidence(changes, requestInfo.IpAddress);
        events.Add(ev);
        return ev;
    }

    /// <summary>La apertura de una consulta. Entrar a una organización usa el mismo evento que las demás entradas de Plataforma.</summary>
    internal SecurityEvent RecordScope(Guid? tenantId, string reason)
    {
        if (tenantId is not { } id) return Record(SecurityEventType.PlatformWorkInspected, reason, new SecurityEventChanges());
        var ev = SecurityEvent.ForPlatformTenantAccess(OperatorId, id, reason, clock.GetUtcNow().UtcDateTime)
            .WithRequestIp(requestInfo.IpAddress);
        events.Add(ev);
        return ev;
    }

    /// <summary>La función y el caso se guardan como referencias técnicas. El motivo lo escribió el operador.</summary>
    internal SecurityEvent RecordCase(SecurityEventType type, Guid? tenantId, string functionKey, Guid caseId, string reason,
        WorkCaseOutcome? outcome = null, int? requested = null)
    {
        var changes = new SecurityEventChanges();
        changes.AddSubject("cases." + functionKey, caseId);
        changes.AddEnum("cases.outcome", null, outcome);
        changes.AddCount("cases.requestedFiles", null, requested);
        return Record(type, reason, changes, tenantId);
    }

    internal void RecordSchedule(string jobId, string reason, ScheduledJobPolicy policy,
        ScheduledJobMode beforeMode, ScheduledJobTimetable before, DateTime? beforePauseUtc)
    {
        var key = "jobs." + jobId;
        var after = policy.Timetable;
        var changes = new SecurityEventChanges();
        changes.AddEnum(key + ".mode", beforeMode, policy.Mode);
        changes.AddCode(key + ".days", Days(before), Days(after));
        changes.AddTime(key + ".timeOfDay", before.TimeOfDay, after.TimeOfDay);
        changes.AddCode(key + ".timeZoneId", before.TimeZoneId, after.TimeZoneId);
        changes.AddUtc(key + ".pausedUntilUtc", beforePauseUtc, policy.PausedUntilUtc);
        Record(SecurityEventType.ScheduledJobChanged, reason, changes);

        static string Days(ScheduledJobTimetable value) => value.Days.Count == 0 ? "daily" : string.Join(',', value.Days);
    }
}
