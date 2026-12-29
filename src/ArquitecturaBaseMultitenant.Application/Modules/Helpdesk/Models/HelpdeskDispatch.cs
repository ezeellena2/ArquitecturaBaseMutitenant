using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Estado que el turno debe volver a encontrar antes de aplicar la respuesta.</summary>
public sealed record HelpdeskDispatch(HelpdeskTicketTarget Target, int Revision, HelpdeskDeliveryState State,
    string? JiraId, HelpdeskTicketDraft? Draft, bool Refresh)
{
    public override string ToString() => nameof(HelpdeskDispatch);
}
