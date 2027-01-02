using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>
/// Recupera la respuesta guardada de una pregunta de un canal, con lo que consultó y las opciones que esa persona puede ver ahora.
/// Si la respuesta nombra a alguien que empezó su baja, no se entrega.
/// </summary>
internal sealed class AssistantPersonReplyBuilder(IAssistantTurnRepository turns, IAssistantDurableRepository durable,
    AssistantSnapshotPrivacyGuard privacy, AssistantConversationPolicy policy, AssistantChannelReadsBuilder reads,
    IAssistantProposalRepository proposals, AssistantProposalBuilder views, TimeProvider clock)
{
    internal async Task<LinkedPersonReply?> BuildAsync(ExecutionActor actor, Guid turnId, CancellationToken ct)
    {
        if (actor.TenantId is not { } tenant || await turns.FindChannelQuestionAsync(actor.OwnerUserId, turnId, ct) is not { } question
            || await turns.GetAsync(actor.OwnerUserId, actor.Access, turnId, false, ct) is not AssistantTurn turn
            || await turns.GetWorkAsync(turnId, false, ct) is not { Channel: not null } work) return null;
        var receipt = new LinkedPersonTurn(tenant, actor.OwnerUserId, question.Origin, question.Origin.MessageId, question.ConversationId, turnId);
        var state = turn.Status switch
        {
            AssistantTurnStatus.Complete => LinkedPersonAnswerState.Complete,
            AssistantTurnStatus.Stopped => LinkedPersonAnswerState.Stopped,
            AssistantTurnStatus.Failed => await WasRevokedAsync(actor, turn, ct) ? LinkedPersonAnswerState.Revoked : LinkedPersonAnswerState.Failed,
            _ => work.DeadlineAtUtc <= clock.GetUtcNow().UtcDateTime ? LinkedPersonAnswerState.Expired : LinkedPersonAnswerState.Pending,
        };
        if (state != LinkedPersonAnswerState.Complete) return new(receipt, new(state, null), []);

        var messages = await turns.ListMessagesAsync(actor.OwnerUserId, actor.Access, turn.ConversationId, ct, [turn.AssistantMessageId]);
        var visible = await policy.FilterHistoryLinksAsync(messages, ct);
        if (visible.IsFailure || visible.Value is not [var message] || !await NamesOnlyCurrentPeopleAsync(actor, turn, ct))
            return new(receipt, new(LinkedPersonAnswerState.Revoked, null), []);
        return new(receipt, new(LinkedPersonAnswerState.Complete, message.Text)
        {
            MessageId = message.Id,
            Proposal = message.Proposal is { Kind: AssistantProposalKind.Action, Id: var proposalId }
                && await proposals.FindAsync(actor.OwnerUserId, actor.Access, proposalId, ct) is { } proposal
                    ? LinkedPersonProposalPolicy.From((await views.BuildAsync(proposal, ct)).Response) : null,
            Choices = [.. (message.Choices ?? []).Select(choice => new LinkedPersonChoice(Guid.Parse(choice.Id), choice.Label))],
        }, reads.Restore(turn.ChannelReads));
    }

    private async Task<bool> NamesOnlyCurrentPeopleAsync(ExecutionActor actor, AssistantTurn turn, CancellationToken ct)
    {
        var history = (await turns.ListHistoryPrivacyAsync(actor.OwnerUserId, actor.Access, turn.ConversationId, ct))
            .Where(row => row.Id == turn.AssistantMessageId).ToArray();
        return history is [{ PrivacySubjectsKnown: true } row]
            && (await privacy.CheckAsync(actor.OwnerUserId, row.SubjectUserIds, ct)).IsSuccess
            && (await policy.CheckMemberSubjectsAsync(actor.Access, row.SubjectMemberIds ?? [], ct)).IsSuccess;
    }

    private async Task<bool> WasRevokedAsync(ExecutionActor actor, AssistantTurn turn, CancellationToken ct) =>
        await durable.GetByIdAsync(actor.OwnerUserId, actor.Access, turn.BindingId, ct) is { SnapshotJson: { } snapshot }
        && AssistantTurnJson.Restore<AssistantTurnSnapshot>(snapshot).ErrorCode == AssistantErrors.TurnAccessRevokedCode;
}
