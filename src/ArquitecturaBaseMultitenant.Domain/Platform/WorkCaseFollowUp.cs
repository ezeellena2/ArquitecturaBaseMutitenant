using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Platform;

/// <summary>Lo que se comprobó de un resultado dudoso. «No salió» exige una prueba: no encontrar nada no alcanza.</summary>
public enum WorkCaseOutcome
{
    [JsonStringEnumMemberName("accepted")] Accepted,
    [JsonStringEnumMemberName("notSent")] NotSent,
}

/// <summary>
/// El seguimiento de un caso trabado: quién lo mira y qué se comprobó. No cambia turnos ni entregas. El operador y su motivo quedan en el evento
/// de seguridad, y acá va solo la referencia.
/// </summary>
public sealed class WorkCaseFollowUp : Entity, IGrowsWithoutBound
{
    private WorkCaseFollowUp() { }

    /// <summary>Sin organización, el caso es de Plataforma.</summary>
    public Guid? OrganizationId { get; private set; }
    public string FunctionKey { get; private set; } = null!;
    public Guid CaseId { get; private set; }
    public Guid? TakenEventId { get; private set; }
    public DateTime? TakenAtUtc { get; private set; }
    public WorkCaseOutcome? Outcome { get; private set; }
    public Guid? ResolvedEventId { get; private set; }
    public DateTime? ResolvedAtUtc { get; private set; }
    public int Revision { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public static WorkCaseFollowUp For(Guid? organizationId, string functionKey, Guid caseId)
    {
        if (organizationId == Guid.Empty || caseId == Guid.Empty) throw new ArgumentException("The case identity is required.");
        ArgumentException.ThrowIfNullOrWhiteSpace(functionKey);
        return new WorkCaseFollowUp { OrganizationId = organizationId, FunctionKey = functionKey, CaseId = caseId };
    }

    /// <summary>También lo pasa: quien lo toma con la última versión a la vista reemplaza a quien lo tenía.</summary>
    public void Take(Guid eventId, DateTime nowUtc)
    {
        TakenEventId = Required(eventId);
        TakenAtUtc = nowUtc;
        Touch(nowUtc);
    }

    public void Release(DateTime nowUtc)
    {
        TakenEventId = null;
        TakenAtUtc = null;
        Touch(nowUtc);
    }

    public void Resolve(WorkCaseOutcome outcome, Guid eventId, DateTime nowUtc)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        Outcome = outcome;
        ResolvedEventId = Required(eventId);
        ResolvedAtUtc = nowUtc;
        Release(nowUtc);
    }

    private void Touch(DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC is required.", nameof(nowUtc));
        UpdatedAtUtc = nowUtc;
        Revision++;
    }

    private static Guid Required(Guid eventId) =>
        eventId != Guid.Empty ? eventId : throw new ArgumentException("The security event is required.", nameof(eventId));
}
