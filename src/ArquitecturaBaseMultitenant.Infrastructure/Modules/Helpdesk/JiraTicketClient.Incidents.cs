using System.Globalization;
using System.Net;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Resources;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>En SOP la referencia de Plataforma nunca sustituye a la identidad de un pedido de organización.</summary>
internal sealed partial class JiraTicketClient
{
    internal async Task<HelpdeskTicketResult> FindIncidentAsync(string reference, CancellationToken ct)
    {
        if (!IsPlatformReference(reference)) return new(HelpdeskTicketOutcome.Inaccessible);
        return await FindIssueAsync($"{ProjectQuery} AND labels = \"{reference}\"",
            issue => IsIncident(issue, reference), ct);
    }

    internal Task<HelpdeskTicketResult> CreateIncidentAsync(HelpdeskPlatformIncidentDraft draft, CancellationToken ct) =>
        IsPlatformReference(draft.Reference) ? PostIncidentAsync(draft.Summary, [Customer, draft.Reference], ct)
            : Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Inaccessible));

    internal Task<HelpdeskTicketResult> CreateIncidentAsync(HelpdeskTicketTarget target, CancellationToken ct) =>
        target.IsValid ? PostIncidentAsync(HelpdeskTexts.Get("Request.SystemFailureTitle", CultureInfo.CurrentUICulture),
            [Customer, target.OrganizationLabel, target.RequestLabel], ct)
            : Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Inaccessible));

    private async Task<HelpdeskTicketResult> PostIncidentAsync(string summary, string[] labels, CancellationToken ct)
    {
        if (!NumericId(Jira.ProblemIssueTypeId))
            return new(HelpdeskTicketOutcome.Inaccessible);
        var fields = new
        {
            project = new { key = Jira.ProjectKey },
            issuetype = new { id = Jira.ProblemIssueTypeId },
            summary,
            labels,
        };
        var response = await SendJsonAsync<Issue>(HttpMethod.Post, IssuePath, new { fields }, HttpStatusCode.Created, ct);
        if (response.Data is not { } issue) return response.Failure;
        return IdentityMatches(issue) ? new(HelpdeskTicketOutcome.Linked, issue.Id, issue.Key)
            : new(HelpdeskTicketOutcome.Uncertain, RetryAfter: response.Failure.RetryAfter);
    }

    internal async Task<HelpdeskTicketResult> ReadIncidentAsync(string reference, string jiraId, CancellationToken ct)
    {
        if (!IsPlatformReference(reference) || !NumericId(jiraId)) return new(HelpdeskTicketOutcome.Inaccessible);
        return await ReadIssueAsync(jiraId, issue => IsIncident(issue, reference), ct);
    }

    internal async Task<HelpdeskConversationResult> IncidentHistoryAsync(string reference, string jiraId, CancellationToken ct)
    {
        var issue = await ReadIncidentAsync(reference, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked) return new(issue.Outcome, [], [], false);
        return await ReadThreadAsync(jiraId, true, ct);
    }

    internal async Task<HelpdeskTicketResult> ReopenIncidentAsync(string reference, string jiraId, Guid messageId, CancellationToken ct)
    {
        if (messageId == Guid.Empty) return new(HelpdeskTicketOutcome.Rejected);
        var issue = await ReadIncidentAsync(reference, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked || issue.Status != HelpdeskRequestStatus.Resolved) return issue;
        return await TransitionAsync(jiraId, ct);
    }

    internal async Task<HelpdeskTicketResult> CommentIncidentAsync(string reference, string jiraId, Guid messageId,
        string text, CancellationToken ct)
    {
        var notice = HelpdeskTexts.Get("Helpdesk.IncidentRecurred", CultureInfo.CurrentUICulture);
        if (messageId == Guid.Empty || text != notice) return new(HelpdeskTicketOutcome.Rejected);
        var issue = await ReadIncidentAsync(reference, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked) return issue;
        if (issue.Status == HelpdeskRequestStatus.Resolved) return new(HelpdeskTicketOutcome.Rejected);
        return await SendCommentAsync(jiraId, messageId, notice, false, ct);
    }

    private bool IsIncident(Issue issue, string reference) =>
        issue.Fields is { Project.Key: "SOP", Labels: { Length: 2 } labels } && IdentityMatches(issue)
        && labels.Contains(Customer, StringComparer.Ordinal) && labels.Contains(reference, StringComparer.Ordinal);

    private static bool IsPlatformReference(string reference) =>
        reference is { Length: 34 } && Guid.TryParseExact(reference.AsSpan(2), "N", out var id)
        && id != Guid.Empty && new HelpdeskIncidentTarget(null, id).Reference == reference;
}
