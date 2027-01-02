using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Helpdesk;

/// <summary>Dos hosts comparten exclusivamente esta copia en memoria. Los efectos pierden el acuse a propósito.</summary>
internal sealed class HelpdeskIncidentSimulation : IHelpdeskPlatformIncidentClient, IHelpdeskTicketClient, IHelpdeskConversationClient
{
    private readonly Lock gate = new();
    private readonly TaskCompletionSource first = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<string, Ticket> issues = [];
    private readonly Dictionary<string, HelpdeskTicketChange> requests = [];
    private int creates, reopens, comments, lookups, reads;
    public int Creates => Volatile.Read(ref creates);
    public int Reopens => Volatile.Read(ref reopens);
    public int Comments => Volatile.Read(ref comments);
    public int Lookups => Volatile.Read(ref lookups);
    public int Reads => Volatile.Read(ref reads);
    public Task FirstCreation => first.Task;
    public bool Hidden { get; set; }
    public DateTime? ActionAtUtc { get; set; }

    private sealed class Ticket(string number)
    {
        public string Number => number;
        public DateTime UpdatedAtUtc { get; private set; } = Now();
        public void Touch() => UpdatedAtUtc = Now();
        public List<HelpdeskStatusChange> History { get; } = [];
        public List<HelpdeskComment> Messages { get; } = [];
        public void Change(HelpdeskRequestStatus status, DateTime at)
        {
            History.Add(new((History.Count + 1).ToString(CultureInfo.InvariantCulture), status, at));
            Touch();
        }
    }

    private static DateTime Now() => StoredInstant.Truncate(TimeProvider.System.GetUtcNow().UtcDateTime);

    /// <summary>Un pedido ya vinculado que se movió en Jira. Aparece en la misma búsqueda que las fallas.</summary>
    public void Move(HelpdeskTicketTarget target, string number)
    {
        lock (gate) requests[number] = new(target, number, Now());
    }

    public void Close(string reference, DateTime at)
    {
        lock (gate) issues[reference].Change(HelpdeskRequestStatus.Resolved, at);
    }

    public Task<HelpdeskTicketResult> CreateAsync(HelpdeskPlatformIncidentDraft draft, CancellationToken ct)
    {
        lock (gate)
        {
            var id = Interlocked.Increment(ref creates);
            issues.Add(draft.Reference, new((70000 + id).ToString(CultureInfo.InvariantCulture)));
            first.TrySetResult();
            return Lost();
        }
    }

    public Task<HelpdeskTicketResult> FindAsync(string reference, CancellationToken ct)
    {
        lock (gate)
            return Task.FromResult(!Hidden && issues.TryGetValue(reference, out var row)
                ? new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, row.Number)
                : new HelpdeskTicketResult(HelpdeskTicketOutcome.Missing));
    }

    private Ticket Current(string reference, string number)
    {
        var row = issues[reference];
        Assert.Equal(row.Number, number);
        return row;
    }

    public Task<HelpdeskTicketResult> ReadAsync(string reference, string jiraId, CancellationToken ct)
    {
        lock (gate)
        {
            reads++;
            var row = Current(reference, jiraId);
            return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Linked, jiraId, "SOP-" + jiraId,
                row.UpdatedAtUtc, row.History.LastOrDefault()?.Status ?? HelpdeskRequestStatus.Received));
        }
    }

    public Task<HelpdeskConversationResult> ReadConversationAsync(string reference, string jiraId, CancellationToken ct)
    {
        lock (gate)
        {
            var row = Current(reference, jiraId);
            return Task.FromResult(new HelpdeskConversationResult(HelpdeskTicketOutcome.Linked,
                row.Messages.ToArray(), row.History.ToArray(), true));
        }
    }

    public Task<HelpdeskTicketResult> ReopenAsync(string reference, string jiraId, Guid messageId, CancellationToken ct)
    {
        lock (gate)
        {
            Interlocked.Increment(ref reopens);
            Current(reference, jiraId).Change(HelpdeskRequestStatus.InProgress, ActionAtUtc ?? TimeProvider.System.GetUtcNow().UtcDateTime);
            return Lost();
        }
    }

    public Task<HelpdeskTicketResult> CommentAsync(string reference, string jiraId, Guid messageId, string text, CancellationToken ct)
    {
        lock (gate)
        {
            var id = Interlocked.Increment(ref comments);
            var now = ActionAtUtc ?? TimeProvider.System.GetUtcNow().UtcDateTime;
            var row = Current(reference, jiraId);
            row.Messages.Add(new(id.ToString(CultureInfo.InvariantCulture), null, now, now, messageId));
            row.Touch();
            return Lost();
        }
    }

    private static Task<HelpdeskTicketResult> Lost() => Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Uncertain));

    public Task<HelpdeskTicketResult> FindAsync(HelpdeskTicketTarget target, CancellationToken ct)
    {
        Interlocked.Increment(ref lookups);
        return Task.FromResult(new HelpdeskTicketResult(HelpdeskTicketOutcome.Missing));
    }

    public Task<HelpdeskTicketChanges> ChangesAsync(string? nextPageToken, CancellationToken ct)
    {
        lock (gate)
        {
            HelpdeskTicketChange[] all = [.. issues.Values.Select(row => new HelpdeskTicketChange(default, row.Number, row.UpdatedAtUtc))
                .Concat(requests.Values).OrderBy(change => change.UpdatedAtUtc).ThenBy(change => change.JiraId, StringComparer.Ordinal)];
            var start = nextPageToken is null ? 0 : int.Parse(nextPageToken, CultureInfo.InvariantCulture);
            var end = start + IHelpdeskTicketClient.PageSize;
            return Task.FromResult(new HelpdeskTicketChanges(HelpdeskTicketOutcome.Linked,
                all.Skip(start).Take(IHelpdeskTicketClient.PageSize).ToArray(),
                end < all.Length ? end.ToString(CultureInfo.InvariantCulture) : null));
        }
    }

    public Task<HelpdeskTicketResult> CreateAsync(HelpdeskTicketDraft draft, CancellationToken ct) => throw new NotSupportedException();
    public Task<HelpdeskTicketResult> ReadAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) => throw new NotSupportedException();
    public Task<HelpdeskConversationResult> ReadConversationAsync(HelpdeskTicketTarget target, string jiraId, CancellationToken ct) => throw new NotSupportedException();
    public Task<HelpdeskTicketResult> ReopenAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, CancellationToken ct) => throw new NotSupportedException();
    public Task<HelpdeskTicketResult> CommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) => throw new NotSupportedException();
    public Task<HelpdeskTicketResult> JoinCommentAsync(HelpdeskTicketTarget target, string jiraId, Guid messageId, string text, CancellationToken ct) => throw new NotSupportedException();
}

/// <summary>El ensayo nunca resuelve el cliente real de Jira, tampoco para una organización.</summary>
internal static class HelpdeskIncidentSimulationRegistration
{
    internal static void AddHelpdeskIncidentSimulation(this IServiceCollection services, HelpdeskIncidentSimulation jira)
    {
        services.RemoveAll<IHelpdeskTicketClient>();
        services.RemoveAll<IHelpdeskConversationClient>();
        services.RemoveAll<IHelpdeskPlatformIncidentClient>();
        services.AddSingleton<IHelpdeskTicketClient>(jira);
        services.AddSingleton<IHelpdeskConversationClient>(jira);
        services.AddSingleton<IHelpdeskPlatformIncidentClient>(jira);
        services.AddHelpdeskIncidentSteps();
    }
}
