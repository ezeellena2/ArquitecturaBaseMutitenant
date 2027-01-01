using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;

/// <summary>Solo relectura local de instalación y versión durante la reserva del pedido.</summary>
public interface IHelpdeskJiraSelectionReader
{
    Task<bool> IsCurrentAsync(HelpdeskJiraSelection selection, HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, Guid authorizationId, CancellationToken ct);
}
