using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

/// <summary>Un envío por turno. Si el acuse se perdió, solo se busca la marca de la cuenta técnica.</summary>
internal sealed class HelpdeskConversationDeliveryStep(IHelpdeskOutgoingService writer, HelpdeskSyncGuard guard,
    IHelpdeskConversationClient client, TimeProvider clock, ILogger<HelpdeskConversationDeliveryStep> logger) : IHelpdeskSyncStep
{
    public Task<Result> ExecuteAsync(Guid requestId, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "HelpdeskConversationDelivery", async () =>
        {
            if (!await guard.IsEnabledAsync(ct)) return Result.Success();
            var prepared = await writer.PrepareAsync(requestId, ct);
            if (prepared.IsFailure) return prepared.Error;
            var work = prepared.Value;
            if (work is null) return Result.Success();
            if (work.Reopen)
            {
                var move = await client.ReopenAsync(work.Target, work.JiraId, work.MessageId, ct);
                if (move.Outcome != HelpdeskTicketOutcome.Linked)
                    return await writer.FinishAsync(work, move, ct);
                var reopened = await writer.ReopenedAsync(work, ct);
                if (reopened.IsFailure) return reopened.Error;
                work = reopened.Value;
                if (work is null) return Result.Success();
            }

            if (!await guard.IsEnabledAsync(ct))
                return await writer.FinishAsync(work, new(HelpdeskTicketOutcome.Unavailable), ct);
            var result = work.CheckOnly ? await FindAsync(work, ct)
                : work.IsJoin ? await client.JoinCommentAsync(work.Target, work.JiraId, work.MessageId, work.Text, ct)
                : await client.CommentAsync(work.Target, work.JiraId, work.MessageId, work.Text, ct);
            return await writer.FinishAsync(work, result, ct);
        });

    private async Task<HelpdeskTicketResult> FindAsync(HelpdeskOutgoing work, CancellationToken ct)
    {
        var page = await client.ReadConversationAsync(work.Target, work.JiraId, ct);
        if (!page.Complete || page.Outcome != HelpdeskTicketOutcome.Linked)
            return new(page.Outcome == HelpdeskTicketOutcome.Linked ? HelpdeskTicketOutcome.Unavailable : page.Outcome);
        var matches = page.Comments.Where(c => c.MessageId == work.MessageId && c.JoinReceipt == work.IsJoin).Take(2).ToArray();
        return matches.Length switch
        {
            1 => new(HelpdeskTicketOutcome.Linked, matches[0].Id),
            0 => new(HelpdeskTicketOutcome.Uncertain),
            _ => new(HelpdeskTicketOutcome.Ambiguous),
        };
    }
}
