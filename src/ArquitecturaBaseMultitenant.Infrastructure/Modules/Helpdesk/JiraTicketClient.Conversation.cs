using System.Net;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;

/// <summary>Valida el pedido antes de cada operación. Solo las páginas íntegras prueban una ausencia.</summary>
internal sealed partial class JiraTicketClient
{
    public async Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct)
    {
        var issue = await ReadAsync(target, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked) return new(issue.Outcome, [], [], false);
        return await ReadThreadAsync(jiraId, false, ct);
    }

    private async Task<HelpdeskConversationResult> ReadThreadAsync(string jiraId, bool incident, CancellationToken ct)
    {
        var self = await GetAsync<Account>("rest/api/3/myself", ct);
        if (string.IsNullOrWhiteSpace(self?.AccountId) || incident && self.AccountId != accountId)
            return new(HelpdeskTicketOutcome.Unavailable, [], [], false);

        var comments = new List<HelpdeskComment>();
        var history = new List<HelpdeskStatusChange>();
        var path = $"{IssuePath}/{jiraId}";
        if (await ReadPagesAsync<Comment>($"{path}/comment", false,
                item => AppendComment(item, self.AccountId, comments), ct)
            && await ReadHistoryAsync(path, history, ct))
        {
            if (incident) comments.RemoveAll(c => c.MessageId is null || c.JoinReceipt);
            return new(HelpdeskTicketOutcome.Linked, comments, history, true);
        }

        return new(HelpdeskTicketOutcome.Unavailable,
            comments.Where(c => c.Text is null && c.MessageId is null).ToArray(), [], false);
    }

    public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId,
        Guid messageId, string text, CancellationToken ct) =>
        PostCommentAsync(target, jiraId, messageId, text, false, ct);

    public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId,
        Guid messageId, string text, CancellationToken ct) =>
        PostCommentAsync(target, jiraId, messageId, text, true, ct);

    private async Task<HelpdeskTicketResult> PostCommentAsync(HelpdeskTicketTarget target, string jiraId,
        Guid messageId, string text, bool isJoin, CancellationToken ct)
    {
        if (messageId == Guid.Empty || string.IsNullOrWhiteSpace(text)) return new(HelpdeskTicketOutcome.Rejected);
        var issue = await ReadAsync(target, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked) return issue;

        return await SendCommentAsync(jiraId, messageId, text, isJoin, ct);
    }

    private async Task<HelpdeskTicketResult> SendCommentAsync(string jiraId, Guid messageId, string text, bool isJoin,
        CancellationToken ct)
    {
        var content = TextLines(text);
        if (!isJoin) content = content.Prepend(Paragraph($"[soporte:{messageId:N}]"));
        var body = new { type = "doc", version = 1, content };
        object request = isJoin
            ? new { body, properties = new[] { new { key = JoinProperty, value = new { messageId = messageId.ToString("N") } } } }
            : new { body };
        var response = await SendJsonAsync<CreatedComment>(HttpMethod.Post, $"{IssuePath}/{jiraId}/comment", request,
            HttpStatusCode.Created, ct);
        return NumericId(response.Data?.Id) ? new(HelpdeskTicketOutcome.Linked, response.Data!.Id) : response.Failure;
    }

    public async Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, CancellationToken ct)
    {
        if (messageId == Guid.Empty) return new(HelpdeskTicketOutcome.Rejected);
        var issue = await ReadAsync(target, jiraId, ct);
        if (issue.Outcome != HelpdeskTicketOutcome.Linked || issue.Status != HelpdeskRequestStatus.Resolved) return issue;
        return await TransitionAsync(jiraId, ct);
    }

    private async Task<HelpdeskTicketResult> TransitionAsync(string jiraId, CancellationToken ct)
    {
        var path = $"{IssuePath}/{jiraId}/transitions";
        var page = await GetAsync<TransitionPage>(path, ct);
        if (page?.Transitions is not { } transitions) return new(HelpdeskTicketOutcome.Unavailable);
        // Un tablero puede tener varias columnas en curso, o ninguna. Alcanza con que el pedido deje de estar resuelto.
        var match = First("indeterminate") ?? First("new");
        if (match is null) return new(HelpdeskTicketOutcome.Rejected);
        var body = new { transition = new { id = match.Id } };
        return (await SendJsonAsync<object>(HttpMethod.Post, path, body, HttpStatusCode.NoContent, ct)).Failure;

        Transition? First(string category) =>
            transitions.FirstOrDefault(t => t?.To?.StatusCategory?.Key == category && NumericId(t.Id));
    }

    private async Task<T?> GetAsync<T>(string path, CancellationToken ct) where T : class =>
        (await SendJsonAsync<T>(HttpMethod.Get, path, null, HttpStatusCode.OK, ct)).Data;

    private async Task<bool> ReadPagesAsync<T>(string path, bool history, Func<T, bool> accept, CancellationToken ct)
        where T : class, IRow
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        int? total = null;
        do
        {
            var expand = history ? string.Empty : "expand=properties&";
            var url = FormattableString.Invariant($"{path}?{expand}startAt={seen.Count}&maxResults={PageSize}");
            var page = await GetAsync<OffsetPage<T>>(url, ct);
            if (page is not { Total: >= 0, MaxResults: > 0 } || page.StartAt != seen.Count) return false;
            total ??= page.Total;
            var rows = history ? page.Values : page.Comments;
            if (rows is null || total != page.Total || rows.Length > page.MaxResults
                || rows.Length > total - seen.Count || (rows.Length == 0 && total > seen.Count)
                || (history && page.IsLast != (seen.Count + rows.Length == total))) return false;
            foreach (var row in rows)
                if (row is null || !NumericId(row.Id) || !seen.Add(row.Id!) || !accept(row)) return false;
        } while (seen.Count < total);
        return true;
    }

    private async Task<bool> ReadHistoryAsync(string path, List<HelpdeskStatusChange> history, CancellationToken ct)
    {
        var changes = new List<Change>();
        if (!await ReadPagesAsync<Change>($"{path}/changelog", true, change =>
            {
                if (change.Items is null || change.Items.Any(i => i is null)) return false;
                if (change.Items.Any(i => i.FieldId == "status")) changes.Add(change);
                return true;
            }, ct)) return false;
        if (changes.Count == 0) return true;

        var types = await GetAsync<IssueType[]>("rest/api/3/project/SOP/statuses", ct);
        if (types is null) return false;
        var states = new Dictionary<string, HelpdeskRequestStatus>(StringComparer.Ordinal);
        foreach (var type in types)
        {
            if (type?.Statuses is null) return false;
            foreach (var state in type.Statuses)
            {
                if (state?.Id is not { } id || StatusOf(state.StatusCategory?.Key) is not { } status
                    || (states.TryGetValue(id, out var prior) && prior != status)) return false;
                states[id] = status;
            }
        }
        foreach (var change in changes)
        {
            var moves = change.Items!.Where(i => i.FieldId == "status").ToArray();
            if (moves.Length != 1 || moves[0].To is not { } to || !states.TryGetValue(to, out var next)
                || Updated(change.Created) is not { } date || (history.Count > 0 && date < history[^1].OccurredAtUtc))
                return false;
            history.Add(new(change.Id!, next, date));
        }
        return true;
    }

    private static HelpdeskRequestStatus? StatusOf(string? key) => key switch
    {
        "new" => HelpdeskRequestStatus.Received,
        "indeterminate" => HelpdeskRequestStatus.InProgress,
        "done" => HelpdeskRequestStatus.Resolved,
        _ => null,
    };

    private interface IRow { string? Id { get; } }
    private sealed record OffsetPage<T>(int? StartAt, int? MaxResults, int? Total, bool? IsLast, T[]? Comments, T[]? Values);
    private sealed record Change(string? Id, string? Created, ChangeItem[]? Items) : IRow;
    private sealed record ChangeItem(string? FieldId, string? To);
    private sealed record IssueType(State[]? Statuses);
    private sealed record State(string? Id, KeyField? StatusCategory);
    private sealed record TransitionPage(Transition[]? Transitions);
    private sealed record Transition(string? Id, StatusField? To);
    private sealed record CreatedComment(string? Id);
    private sealed record Account(string? AccountId);
}
