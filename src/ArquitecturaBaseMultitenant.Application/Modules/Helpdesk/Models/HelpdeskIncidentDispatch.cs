namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Reserva de una lectura de Sistema. El id de comentario sobrevive al intento y nunca lleva diagnóstico.</summary>
public sealed record HelpdeskIncidentDispatch(HelpdeskIncidentTarget Target, string? JiraId, Guid AttemptId, long Occurrences,
    DateTime LastOccurredAtUtc, Guid? Resolution, DateTime? ClosedAtUtc, Guid? ReopenedResolution,
    Guid? MessageId, bool CheckOnly)
{
    public override string ToString() => nameof(HelpdeskIncidentDispatch);
}

/// <summary>Plataforma tiene un destino propio sin organización. El identificador vacío siempre es inválido.</summary>
public readonly record struct HelpdeskIncidentTarget(Guid? OrganizationId, Guid RequestId)
{
    public bool IsPlatform => OrganizationId is null;
    public bool IsValid => OrganizationId != Guid.Empty && RequestId != Guid.Empty;
    public string Reference => $"S-{RequestId:N}";
    public static implicit operator HelpdeskIncidentTarget(HelpdeskTicketTarget target) =>
        new(target.OrganizationId, target.RequestId);
    public override string ToString() => nameof(HelpdeskIncidentTarget);
}
