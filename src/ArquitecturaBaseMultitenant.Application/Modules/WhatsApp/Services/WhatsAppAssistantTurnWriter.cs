using ArquitecturaBaseMultitenant.Application.Common.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Actions;
using ArquitecturaBaseMultitenant.Application.Services.ConversationTopics;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantTurnWriter(ConversationActionCatalog catalog, WhatsAppAssistantCounterGuard counter,
    WhatsAppReplyIssuer replies, WhatsAppAssistantActionWriter actions,
    IStructuredMissingFormSink missingForms, IStructuredFormSource forms, ConversationTopicWriter<WhatsAppUnansweredTopic> topicWriter,
    WhatsAppAppOnlyFormReplyBuilder appOnlyForms)
{
    internal void SaveDraft(WhatsAppChat chat, Guid turnId, ConversationAgentConfig config, string? text, DateTime nowUtc)
    {
        var limits = chat.Inbox == WhatsAppInbox.Internal ? config.Limits.Internal : config.Limits.Customers;
        if (WhatsAppReplyPolicy.Check(text, limits.MaxReplyLength) is { IsSuccess: true } valid)
            actions.SaveDraft(chat, turnId, valid.Value, nowUtc, config.Identity?.Id);
    }

    internal async Task<Result> ApplyAsync(WhatsAppChat chat, WhatsAppPreparedConversationTurn prepared,
        ConversationProposal proposal, ConversationAgentConfig config, DateTime nowUtc, CancellationToken ct)
    {
        var turn = await ReadLiveCandidatesAsync(prepared, proposal, ct);
        var documentTurnId = prepared.Menu.Input == ConversationInputKind.Document ? turn.TurnId : (Guid?)null;
        var limits = ConversationCasePolicy.LimitsFor(config, turn.Inbox);
        var planned = catalog.Plan(turn, prepared.Menu, config, proposal, limits);
        if (planned.IsFailure)
            return await HandoffAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed, config.Profile?.HandoffMessage, nowUtc, ct,
                reasonCode: planned.Error.Code, agentId: turn.AgentId, documentTurnId: documentTurnId);
        var plan = planned.Value;
        var appOnly = await appOnlyForms.FindAsync(turn, proposal.MissingForm, ct);
        if (appOnly is not null) plan = appOnlyForms.Replace(plan, appOnly, config, turn.Inbox, prepared.Menu.Culture);

        WhatsAppAssistantReplyWindow? window = null;
        if (plan.Any(action => action.Candidate is null && action.Text is not null && action.Kind != ConversationActionKind.Handoff))
        {
            var preparedReply = await replies.PrepareAssistantAsync(chat, ct);
            if (preparedReply.IsFailure)
                return await HandoffAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed, config.Profile?.HandoffMessage, nowUtc, ct,
                    agentId: turn.AgentId, documentTurnId: documentTurnId);
            window = preparedReply.Value;
        }

        var admitted = await counter.TryReserveAsync(chat.Id, prepared.TimeZoneId, plan, limits, ct);
        if (admitted.LimitReached is { } reason)
            return await HandoffAsync(chat, reason, config.Profile?.HandoffMessage, nowUtc, ct, admitted.RejectedLimit,
                agentId: turn.AgentId, documentTurnId: documentTurnId);

        var saved = await actions.WriteAsync(chat, turn, plan, window, admitted.Reservations, nowUtc, ct, prepared.SuggestedActions);
        if (saved.IsFailure)
        {
            foreach (var reservation in admitted.Reservations.Values) await counter.ReleaseAsync(reservation, ct);
            return await HandoffAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed, config.Profile?.HandoffMessage, nowUtc, ct,
                reasonCode: saved.Error.Code, agentId: turn.AgentId, documentTurnId: documentTurnId);
        }
        var askedAtUtc = turn.Messages.Last(item => item.Id == turn.TurnId).AtUtc;
        var reporter = turn.Recipient.UserId ?? turn.Recipient.ContactId ?? chat.Id;
        if (appOnly is null && proposal.MissingForm is { } missing)
            await missingForms.RecordAsync(FromTurn(missing), ct);
        if (proposal.UnansweredTopic is { } unanswered)
            await topicWriter.RecordAsync(FromTurn(unanswered), (topic, description, at) => new WhatsAppUnansweredTopic(topic, description, at), ct);
        return Result.Success();

        StructuredMissingForm FromTurn(StructuredMissingForm topic) => topic with
        {
            TurnId = turn.TurnId,
            ChannelConversationId = chat.Id,
            ReporterId = reporter,
            AskedAtUtc = askedAtUtc,
        };
    }

    internal async Task<Result> HandoffAsync(WhatsAppChat chat, WhatsAppNeedsPersonReason reason, string? text, DateTime nowUtc,
        CancellationToken ct, int? replyLimit = null, string? reasonCode = null, Guid? agentId = null, Guid? documentTurnId = null)
    {
        await actions.WriteHandoffAsync(chat, reason, text, nowUtc, ct, replyLimit, reasonCode, agentId, documentTurnId);
        return Result.Success();
    }

    private async Task<ConversationTurn> ReadLiveCandidatesAsync(WhatsAppPreparedConversationTurn prepared, ConversationProposal proposal, CancellationToken ct)
    {
        var turn = prepared.Turn;
        if (turn.Candidates.Count == 0 || proposal.Actions is not { Count: > 0 } supplied ||
            !supplied.Any(action => action is { Kind: ConversationActionKind.OfferForm or ConversationActionKind.AskButtons }))
            return turn;
        var current = await forms.ListOfferCandidatesAsync(turn.Recipient, ct);
        var live = current.Select(candidate => (candidate.DefinitionId, candidate.VersionId)).ToHashSet();
        foreach (var offer in supplied.Where(action => action.Kind == ConversationActionKind.OfferForm && action.DefinitionId is not null))
        {
            if (!prepared.SuggestedActions.ContainsKey(offer.DefinitionId!.Value)
                || turn.Candidates.FirstOrDefault(candidate => candidate.DefinitionId == offer.DefinitionId) is not { } promised) continue;
            var actual = await forms.FindSendableByVersionAsync(turn.Recipient, promised.VersionId, ct);
            if (actual is { Version.AppOnly: false, Version.PublishedWithoutNumber: false, Problems.Count: 0 }
                && actual.Version.DefinitionId == promised.DefinitionId) live.Add((promised.DefinitionId, promised.VersionId));
        }
        return turn with { Candidates = [.. turn.Candidates.Where(candidate => live.Contains((candidate.DefinitionId, candidate.VersionId)))] };
    }
}
