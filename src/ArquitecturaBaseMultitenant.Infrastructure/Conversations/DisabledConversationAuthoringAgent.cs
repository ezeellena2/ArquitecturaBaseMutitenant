using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.Conversations;

internal sealed class DisabledConversationAuthoringAgent : IConversationAuthoringAgent
{
    public Task<Result<ConversationAuthoringDecision>> ProposeAsync(ConversationTurn turn, Guid linkedAccountId,
        StructuredAuthoringSpreadsheetInput? spreadsheet, ConversationAuthoringContinuation? continuation, bool alreadyClarified,
        Func<CancellationToken, Task<bool>> revalidateLink, CancellationToken ct) =>
        Task.FromResult(Result.Failure<ConversationAuthoringDecision>(ConversationAgentErrors.Unavailable));
}
