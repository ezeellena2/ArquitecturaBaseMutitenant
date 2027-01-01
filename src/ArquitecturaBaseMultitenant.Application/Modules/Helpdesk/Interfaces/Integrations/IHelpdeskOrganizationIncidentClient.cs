using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Alta de Sistema con identidad de organización y pedido. No admite texto ni diagnóstico del registro.</summary>
public interface IHelpdeskOrganizationIncidentClient
{
    Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct);
    Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketTarget target, CancellationToken ct);
}
