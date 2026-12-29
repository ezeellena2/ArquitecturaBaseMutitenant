using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Proyección central sin descripción, identidad del autor ni referencias a archivos.</summary>
public sealed class HelpdeskTicket : Entity, IGrowsWithoutBound
{
    private HelpdeskTicket() { }
    private HelpdeskTicket(Guid id) : base(id) { }

    public Guid OrganizationId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public HelpdeskRequestType Type { get; private set; }
    public HelpdeskRequestOrigin Origin { get; private set; }
    public bool IsPrivate { get; private set; }
    public HelpdeskRequestStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime StatusChangedAtUtc { get; private set; }
    public DateTime? ClosedAtUtc { get; private set; }
    public HelpdeskDeliveryState DeliveryState { get; private set; }
    public string? JiraId { get; private set; }
    public string? JiraKey { get; private set; }
    public DateTime? JiraUpdatedAtUtc { get; private set; }
    public int Revision { get; private set; }

    public static HelpdeskTicket From(HelpdeskRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ticket = new HelpdeskTicket(request.Id) { OrganizationId = request.TenantId };
        ticket.Apply(request);
        return ticket;
    }

    public void Apply(HelpdeskRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (Id != request.Id || OrganizationId == Guid.Empty || OrganizationId != request.TenantId)
            throw new InvalidOperationException("Unexpected helpdesk request scope.");
        if (Revision >= request.Revision) return;
        Title = request.Title;
        Type = request.Type;
        Origin = request.Origin;
        IsPrivate = request.Visibility == HelpdeskVisibility.Private;
        Status = request.Status;
        CreatedAtUtc = request.CreatedAtUtc;
        StatusChangedAtUtc = request.StatusChangedAtUtc;
        ClosedAtUtc = request.ClosedAtUtc;
        DeliveryState = request.DeliveryState;
        JiraId = request.JiraId;
        JiraKey = request.JiraKey;
        JiraUpdatedAtUtc = request.JiraUpdatedAtUtc;
        Revision = request.Revision;
    }
}
