using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Reconstruye cada episodio a partir de cambios distintos. Una página incompleta solo permite ocultar retiros explícitos.</summary>
internal sealed class HelpdeskHistoryWriter(IHelpdeskMessageRepository repository, HelpdeskNoticeIssuer? notices = null)
{
    internal async Task<bool> ApplyAsync(HelpdeskRequest request, HelpdeskConversationResult page,
        DateTime nowUtc, CancellationToken ct)
    {
        var complete = page.Complete && page.Outcome == HelpdeskTicketOutcome.Linked;
        var comments = page.Comments.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var history = complete ? Transitions(page.History) : [];
        var changed = false;
        Guid? after = null;
        do
        {
            var batch = await repository.PublishedAsync(request.Id, after, ct);
            foreach (var (fact, message) in batch)
            {
                if (message.CommentId is not { } id) continue;
                var present = comments.Remove(id, out var comment);
                if (!complete && (!present || comment!.Text is not null || comment.MessageId.HasValue)) continue;
                var text = comment is { MessageId: null } ? comment.Text : null;
                if (text is null && message.Text is null) continue;
                if (!message.SyncText(text, comment?.UpdatedAtUtc ?? nowUtc)) continue;
                if (text is null) fact.Withdraw(nowUtc);
                changed = true;
            }
            after = batch.Count < IHelpdeskMessageRepository.BatchSize ? null : batch[^1].Message.Id;
        } while (after.HasValue);

        if (!complete) return changed;
        foreach (var chunk in history.Keys.ToArray().Chunk(IHelpdeskMessageRepository.BatchSize))
            foreach (var known in await repository.KnownAsync(request.Id, chunk, ct)) history.Remove(known);

        var replies = comments.Values.Where(c => c.MessageId is null && !string.IsNullOrWhiteSpace(c.Text))
            .Select(c => new Change("comment:" + c.Id, HelpdeskFactKind.Reply, c.CreatedAtUtc, c));
        var added = new List<HelpdeskFact>();
        foreach (var change in history.Values.Concat(replies).OrderBy(x => x.AtUtc))
        {
            var fact = request.RecordFact(change.Kind, change.Source, change.AtUtc);
            repository.AddFact(fact);
            added.Add(fact);
            if (change.Comment is { } comment)
                repository.Add(HelpdeskMessage.Publish(fact, comment.Id, comment.Text!, comment.UpdatedAtUtc));
            changed = true;
        }
        if (notices is not null) await notices.EnqueueAsync(request.Id, added, nowUtc, ct);
        return changed;
    }

    private static Dictionary<string, Change> Transitions(IReadOnlyList<HelpdeskStatusChange> history)
    {
        var changes = new Dictionary<string, Change>(StringComparer.Ordinal);
        var closed = false;
        foreach (var item in history)
        {
            var resolved = item.Status == HelpdeskRequestStatus.Resolved;
            if (resolved == closed) continue;
            closed = resolved;
            var key = "status:" + item.Id;
            var kind = closed ? HelpdeskFactKind.Resolution : HelpdeskFactKind.Reopening;
            changes.TryAdd(key, new(key, kind, item.OccurredAtUtc, null));
        }
        return changes;
    }

    private sealed record Change(string Source, HelpdeskFactKind Kind, DateTime AtUtc, HelpdeskComment? Comment);
}
