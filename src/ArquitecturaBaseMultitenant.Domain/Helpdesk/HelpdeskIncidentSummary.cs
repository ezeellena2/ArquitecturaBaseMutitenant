using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Proyección descartable, sin autor, conversación, vínculo externo ni diagnóstico técnico.</summary>
public sealed class HelpdeskIncidentSummary : Entity, ITenantOwned, IGrowsWithoutBound
{
    private HelpdeskIncidentSummary() { }
    private HelpdeskIncidentSummary(Guid id) : base(id) { }

    public Guid TenantId { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public DateTime OccurredAtUtc { get; private set; }
    public HelpdeskRequestStatus Status { get; private set; }

    public static HelpdeskIncidentSummary From(Guid id, string reference, DateTime occurredAtUtc, HelpdeskRequestStatus status) =>
        new(id) { Reference = reference, OccurredAtUtc = occurredAtUtc, Status = status };

    public void Update(HelpdeskRequestStatus status) => Status = status;
}
