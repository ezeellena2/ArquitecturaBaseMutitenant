using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Cada operación usa una sola versión de la cuenta de Plataforma. Una rotación no cambia la identidad a mitad de un envío.</summary>
internal sealed class HelpdeskPlatformJiraClient(HttpClient http, IOptions<HelpdeskOptions> options, TimeProvider clock,
    IJiraConnectionRepository connections, IPayloadProtector protector)
    : IHelpdeskTicketClient, IHelpdeskConversationClient, IHelpdeskInterventionClient, IHelpdeskJiraOptionsClient
{
    private static readonly HelpdeskTicketResult Unavailable = new(HelpdeskTicketOutcome.Unavailable);

    public async Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.FindAsync(target, ct) : Unavailable;

    public async Task<IReadOnlyList<HelpdeskInterventionMatch>?> FindMatchesAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.FindMatchesAsync(target, ct) : null;

    public async Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.CreateAsync(draft, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.ReadAsync(target, jiraId, ct) : Unavailable;

    public async Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.ChangesAsync(nextPageToken, ct) : new(HelpdeskTicketOutcome.Unavailable, []);

    public async Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.ReadConversationAsync(target, jiraId, ct) : new(HelpdeskTicketOutcome.Unavailable, [], [], false);

    public async Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.CommentAsync(target, jiraId, messageId, text, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.JoinCommentAsync(target, jiraId, messageId, text, ct) : Unavailable;

    public async Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, CancellationToken ct) =>
        await OpenAsync(ct) is { } client ? await client.ReopenAsync(target, jiraId, messageId, ct) : Unavailable;

    public async Task<HelpdeskJiraSelection?> ReadOptionsAsync(HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, Guid authorizationId, DateTime expiresAtUtc, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!target.IsValid || revision < 1 || authorizationId == Guid.Empty || expiresAtUtc.Kind != DateTimeKind.Utc
            || expiresAtUtc <= clock.GetUtcNow().UtcDateTime || IssueType(type) is not { } issueType
            || options.Value.CustomerLabel is not { Length: > 0 } installation) return null;
        var current = await connections.FindAsync(ct);
        if (current is not { LastTestSucceeded: true, Version: > 0 }
            || Open(current, requirePlatform: true) is not { } client) return null;
        var version = current.Version;
        var list = await client.ReadOptionsAsync(issueType, expiresAtUtc, ct);
        if (list is null) return null;
        var result = new HelpdeskJiraSelection(target, revision, type, authorizationId, version, installation, issueType,
            expiresAtUtc, list.Value.Priorities, list.Value.Components);
        return await IsCurrentAsync(result, target, revision, type, authorizationId, ct) ? result : null;
    }

    public async Task<bool> IsCurrentAsync(HelpdeskJiraSelection selection, HelpdeskTicketTarget target, int revision,
        HelpdeskRequestType type, Guid authorizationId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var row = selection;
        if (target != row.Target || revision != row.Revision || type != row.Type || authorizationId != row.AuthorizationId
            || !target.IsValid || revision < 1 || authorizationId == Guid.Empty || selection.ExpiresAtUtc.Kind != DateTimeKind.Utc)
            return false;
        var current = await connections.FindAsync(ct);
        ct.ThrowIfCancellationRequested();
        return current is { LastTestSucceeded: true, Version: > 0 } && current.Version == selection.ConnectionVersion
            && options.Value.CustomerLabel == selection.Installation && IssueType(type) == selection.IssueTypeId
            && clock.GetUtcNow().UtcDateTime < selection.ExpiresAtUtc;
    }

    private string? IssueType(HelpdeskRequestType type) => options.Value.Jira.ProjectKey != "SOP" ? null : type switch
    {
        HelpdeskRequestType.Problem => options.Value.Jira.ProblemIssueTypeId,
        HelpdeskRequestType.Improvement => options.Value.Jira.ImprovementIssueTypeId,
        _ => null,
    };

    internal async Task<JiraTicketClient?> OpenAsync(CancellationToken ct, bool requirePlatform = false) =>
        Open(await connections.FindAsync(ct), requirePlatform);

    private JiraTicketClient? Open(PlatformJiraConnection? current, bool requirePlatform)
    {
        var config = options.Value;
        var jira = config.Jira;
        // Durante la convivencia solo se admite el origen anterior si aún no se guardó ninguna conexión.
        if (current is null) return requirePlatform || string.IsNullOrWhiteSpace(jira.BaseUrl) ? null : new JiraTicketClient(http, options, clock);
        if (protector.TryUnprotect(current.ProtectedKey, current.Id) is not { Length: > 0 } key) return null;
        var active = new HelpdeskOptions
        {
            CustomerLabel = config.CustomerLabel,
            Jira = new()
            {
                BaseUrl = current.Site,
                AccountEmail = current.AccountEmail.Value,
                ApiToken = key,
                ProjectKey = jira.ProjectKey,
                ProblemIssueTypeId = jira.ProblemIssueTypeId,
                ImprovementIssueTypeId = jira.ImprovementIssueTypeId,
            },
        };
        return new JiraTicketClient(http, Options.Create(active), clock, current.AccountId);
    }
}
