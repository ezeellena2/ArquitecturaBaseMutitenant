using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Última entrada en Listo, aun si después se reabrió. La fecha de edición del ticket no es un cierre.</summary>
internal sealed record HelpdeskIncidentHistory(bool Closed, Guid? Resolution, DateTime? ClosedAtUtc,
    IReadOnlyList<HelpdeskComment> Comments)
{
    internal static HelpdeskIncidentHistory? Read(HelpdeskIncidentTarget target, string jiraId, HelpdeskTicketResult ticket,
        HelpdeskConversationResult page)
    {
        if (!target.IsValid || string.IsNullOrWhiteSpace(jiraId) || ticket.Outcome != HelpdeskTicketOutcome.Linked
            || ticket.JiraId != jiraId || ticket.UpdatedAtUtc is not { Kind: DateTimeKind.Utc } updated
            || ticket.Status is null or HelpdeskRequestStatus.Deleted || !page.Complete
            || page.Outcome != HelpdeskTicketOutcome.Linked) return null;

        var seen = new HashSet<string>(StringComparer.Ordinal);
        HelpdeskStatusChange? previous = null;
        HelpdeskStatusChange? last = null;
        foreach (var change in page.History)
        {
            if (string.IsNullOrWhiteSpace(change.Id) || !seen.Add(change.Id)
                || change.OccurredAtUtc.Kind != DateTimeKind.Utc || change.OccurredAtUtc > updated
                || change.OccurredAtUtc < previous?.OccurredAtUtc || change.Status == HelpdeskRequestStatus.Deleted)
                return null;
            if (change.Status == HelpdeskRequestStatus.Resolved && previous?.Status != HelpdeskRequestStatus.Resolved)
                last = change;
            previous = change;
        }

        if (previous is not null && previous.Status != ticket.Status) return null;
        var closed = ticket.Status == HelpdeskRequestStatus.Resolved;
        if (last is null) return closed ? null : new(false, null, null, page.Comments);
        var key = $"incident:{target.OrganizationId:N}:{target.RequestId:N}:{jiraId}:{last.Id}";
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        return new(closed, new Guid(digest.AsSpan(0, 16)), last.OccurredAtUtc, page.Comments);
    }

    internal int Receipts(Guid id) =>
        Comments.Where(c => c.MessageId == id && !c.JoinReceipt && c.Text is null).Take(2).Count();
}
