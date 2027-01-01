using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Relee la conexión general por operación. Para un incidente global no hay credencial alternativa del módulo.</summary>
internal sealed class HelpdeskPlatformIncidentClient(HelpdeskPlatformJiraClient connection)
    : IHelpdeskPlatformIncidentClient, IHelpdeskOrganizationIncidentClient
{
    private static readonly HelpdeskTicketResult Unavailable = new(HelpdeskTicketOutcome.Unavailable);

    public async Task<HelpdeskTicketResult> FindAsync(string reference, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.FindIncidentAsync(reference, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> CreateAsync(HelpdeskPlatformIncidentDraft draft, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.CreateIncidentAsync(draft, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.FindAsync(target, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.CreateIncidentAsync(target, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> ReadAsync(string reference, string jiraId, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.ReadIncidentAsync(reference, jiraId, ct) : Unavailable;

    public async Task<HelpdeskConversationResult> ReadConversationAsync(string reference, string jiraId, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.IncidentHistoryAsync(reference, jiraId, ct)
            : new(HelpdeskTicketOutcome.Unavailable, [], [], false);

    public async Task<HelpdeskTicketResult> ReopenAsync(string reference, string jiraId, Guid messageId, CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.ReopenIncidentAsync(reference, jiraId, messageId, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> CommentAsync(string reference, string jiraId, Guid messageId, string text,
        CancellationToken ct) =>
        await OpenAsync(ct) is { } jira ? await jira.CommentIncidentAsync(reference, jiraId, messageId, text, ct) : Unavailable;

    private Task<JiraTicketClient?> OpenAsync(CancellationToken ct) => connection.OpenAsync(ct, requirePlatform: true);
}
