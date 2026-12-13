using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;

/// <summary>Prepara una sola propuesta con las herramientas de la cuenta vinculada. El canal decide cuándo se ofreció autoría.</summary>
public interface IConversationAuthoringAgent
{
    Task<Result<ConversationAuthoringDecision>> ProposeAsync(ConversationTurn turn, Guid linkedAccountId,
        StructuredAuthoringSpreadsheetInput? spreadsheet, ConversationAuthoringContinuation? continuation, bool alreadyClarified,
        Func<CancellationToken, Task<bool>> revalidateLink, CancellationToken ct);
}

public sealed record ConversationAuthoringContinuation(StructuredAuthoringKind Kind, JsonElement Draft)
{
    public override string ToString() => nameof(ConversationAuthoringContinuation);
}

public sealed record ConversationAuthoringDecision(StructuredAuthoringDraft? Draft = null, StructuredAuthoringDecline? Decline = null,
    string? Clarification = null, bool Handoff = false)
{
    public override string ToString() => nameof(ConversationAuthoringDecision);
}
