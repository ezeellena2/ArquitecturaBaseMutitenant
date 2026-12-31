using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;

/// <summary>Lee una conversación y confirma efectos externos sin mantener transacciones abiertas.</summary>
public interface IHelpdeskConversationClient
{
    Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct);
    Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct);
    Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct);
    Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, CancellationToken ct);
}
