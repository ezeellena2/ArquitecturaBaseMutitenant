using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>La intervención exige el conjunto completo. Una página dudosa no permite elegir ni reanudar el envío.</summary>
internal sealed partial class JiraTicketClient
{
    public async Task<IReadOnlyList<HelpdeskInterventionMatch>?> FindMatchesAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        if (!target.IsValid) return null;
        var body = new
        {
            jql = RequestQuery(target),
            fields = new[] { "project", "labels", "created" },
            maxResults = PageSize,
        };
        var response = await SendAsync(HttpMethod.Post, SearchPath, body, ct);
        if (response.Page is not { Issues: { } issues, IsLast: true, NextPageToken: null } page
            || page.WarningMessages is { Length: > 0 } || page.ErrorMessages is { Length: > 0 } || page.Errors is { Count: > 0 }
            || page.StartAt is not (null or 0) || issues.Length > PageSize
            || page.MaxResults is { } max && (max <= 0 || issues.Length > max)
            || page.Total is { } total && total != issues.Length) return null;

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var keys = new HashSet<string>(StringComparer.Ordinal);
        var matches = new List<HelpdeskInterventionMatch>(issues.Length);
        foreach (var issue in issues)
        {
            if (!Match(issue, out var actual) || actual != target
                || !ids.Add(issue.Id!) || !keys.Add(issue.Key!)
                || Updated(issue.Fields?.Created) is not { } created) return null;
            matches.Add(new(issue.Id!, issue.Key!, created));
        }
        return matches;
    }
}
