using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>
/// Solo SOP de Plataforma. La búsqueda verifica la referencia exacta y única, nunca por texto libre.
/// Cada operación sobre el ticket exige el mismo vínculo. El acuse se reconoce solo en la cuenta técnica.
/// </summary>
public interface IHelpdeskPlatformIncidentClient
{
    Task<HelpdeskTicketResult> FindAsync(string reference, CancellationToken ct);
    Task<HelpdeskTicketResult> CreateAsync(HelpdeskPlatformIncidentDraft draft, CancellationToken ct);
    Task<HelpdeskTicketResult> ReadAsync(string reference, string jiraId, CancellationToken ct);
    Task<HelpdeskConversationResult> ReadConversationAsync(string reference, string jiraId, CancellationToken ct);
    Task<HelpdeskTicketResult> ReopenAsync(string reference, string jiraId, Guid messageId, CancellationToken ct);
    Task<HelpdeskTicketResult> CommentAsync(string reference, string jiraId, Guid messageId, string text, CancellationToken ct);
}
