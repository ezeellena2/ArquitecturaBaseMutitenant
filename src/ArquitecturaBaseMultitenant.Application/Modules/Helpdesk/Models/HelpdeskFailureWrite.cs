namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Solo el lugar, el código y el tipo que B20 obtuvo del servidor. Nunca se proyecta en la organización.</summary>
internal sealed record HelpdeskFailureDiagnosis(string Category, int EventId, string? ExceptionType)
{
    public override string ToString() => nameof(HelpdeskFailureDiagnosis);
}

/// <summary>Cambio privado de Plataforma. Solo un alta modifica el cupo y aporta el diagnóstico inicial.</summary>
internal sealed record HelpdeskFailureWrite(HelpdeskFailureAction Action, HelpdeskFailureIncident Incident,
    DateTime OccurredAtUtc, DateTime RecordedAtUtc, HelpdeskFailureQuota? UpdatedQuota, HelpdeskFailureDiagnosis? Diagnosis)
{
    public override string ToString() => nameof(HelpdeskFailureWrite);
}
