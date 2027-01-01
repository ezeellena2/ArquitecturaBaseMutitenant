using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Una operación del proveedor por llamada, siempre después de confirmar la intención de envío.</summary>
public interface IHelpdeskTicketClient
{
    const int PageSize = 100;

    Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct);
    Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct);
    Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct);
    Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct);
}
