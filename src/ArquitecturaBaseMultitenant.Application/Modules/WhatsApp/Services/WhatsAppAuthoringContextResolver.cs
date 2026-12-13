using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAuthoringContextResolver(WhatsAppAuthoringInputResolver inputs, IWhatsAppChatRepository chats,
    IWhatsAppAssistantActionRepository actions, WhatsAppAgentResolver resolver, WhatsAppConversationTurnBuilder turns,
    IWhatsAppAssistantTurnReader history, WhatsAppRecipientCultureResolver recipientCultures, WhatsAppAssistantTurnPolicy turnPolicy, TimeProvider clock)
{
    internal Task<bool> HasAppliedAsync(Guid chatId, Guid turnId, CancellationToken ct) => actions.HasAppliedTurnAsync(chatId, turnId, ct);

    internal async Task<WhatsAppAuthoringRequest?> ReadDocumentAsync(StructuredIncomingDocument incoming, CancellationToken ct)
    {
        var prepared = await inputs.PrepareAsync(incoming, ct);
        if (prepared.IsFailure || prepared.Value is not { } input || await chats.FindForAssistantTurnAsync(incoming.ConversationId, ct) is not { } chat)
            return null;
        var config = await resolver.ReadStartedAsync(await resolver.ChooseAsync(chat, ct), ct);
        if (config.IsFailure || config.Value.Profile is null ||
            await turns.BuildDocumentAsync(chat, input.Trigger, incoming.Sender, config.Value, clock.GetUtcNow().UtcDateTime, ct) is not { } turn)
            return null;
        var previous = await FindContinuationAsync(chat, input.AccountId, input.Trigger.AtUtc, ct);
        var recent = await history.ListHistoryAsync(chat.Id, input.Trigger.Id, input.Trigger.AtUtc - WhatsAppChatBase.Window, ct);
        var lastSent = recent.FirstOrDefault(item => !item.IsIncoming && item.AtUtc <= input.Trigger.AtUtc);
        var clarification = await FindClarificationAsync(chat, input.AccountId, lastSent, ct);
        return new(turn.Turn, input.Trigger, input.AccountId, chat, previous, Document: input, ClarificationActionId: clarification);
    }

    internal async Task<WhatsAppAuthoringRequest?> ReadMessageAsync(RunWhatsAppAssistantTurn message, WhatsAppPreparedConversationTurn prepared,
        CancellationToken ct)
    {
        var turn = prepared.Turn;
        var trigger = turn.Messages.LastOrDefault(item => item.IsIncoming);
        if (message.Manual || trigger is not { Kind: ConversationInputKind.Text or ConversationInputKind.Audio }
            || trigger.Id != message.MessageId || string.IsNullOrWhiteSpace(trigger.Text)
            || await chats.FindForAssistantTurnAsync(message.ChatId, ct) is not { } chat
            || !WhatsAppAssistantTurnPolicy.IsCurrent(chat, message)
            || await inputs.FindLinkedAccountAsync(chat.Id, turn.ChannelId, trigger.AtUtc, ct) is not { } account
            || !await inputs.CanAskAsync(account, ct)) return null;
        var previous = await FindContinuationAsync(chat, account, trigger.AtUtc, ct);
        var lastSent = turn.Messages.LastOrDefault(item => !item.IsIncoming && item.AtUtc <= trigger.AtUtc);
        var clarification = await FindClarificationAsync(chat, account, lastSent, ct);
        return new(turn, trigger, account, chat, previous, Burst: message, ClarificationActionId: clarification);
    }

    internal async Task<bool> IsCurrentAsync(WhatsAppAuthoringRequest request, CancellationToken ct)
    {
        if (request.Previous is { } previous && previous.ActionId != await actions.FindLatestProposalActionIdAsync(request.Chat.Id, ct))
            return false;
        if (request.Document is { } document) return await inputs.IsCurrentAsync(document, ct);
        return request.Burst is { } message && await turnPolicy.CanRunAsync(ct)
            && await chats.FindForAssistantTurnAsync(message.ChatId, ct) is { } chat
            && WhatsAppAssistantTurnPolicy.IsCurrent(chat, message)
            && await inputs.FindLinkedAccountAsync(chat.Id, request.Turn.ChannelId, request.Trigger.AtUtc, ct) == request.AccountId;
    }

    internal Task<CultureProfile> ReadCultureAsync(WhatsAppChat chat, CancellationToken ct) =>
        recipientCultures.ResolveProfileAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);

    internal async Task<string?> ReadHandoffAsync(WhatsAppChat chat, CancellationToken ct)
    {
        var config = await resolver.ReadStartedAsync(await resolver.ChooseAsync(chat, ct), ct);
        return config.IsSuccess ? config.Value.Profile?.HandoffMessage : null;
    }

    private async Task<Guid?> FindClarificationAsync(WhatsAppChat chat, Guid account, ConversationTurnMessage? lastSent, CancellationToken ct)
    {
        if (lastSent is null || await actions.FindByMessageAsync(chat.Id, lastSent.Id, ct) is not
            { Kind: WhatsAppAuthoringNoticeWriter.ClarificationKind, State: WhatsAppAssistantActionState.Applied } clarification
            || WhatsAppAssistantActionDetails.Read(clarification.Details)?.AuthoringQuestionFor != account)
            return null;
        return clarification.Id;
    }

    private async Task<WhatsAppAuthoringContinuation?> FindContinuationAsync(WhatsAppChat chat, Guid accountId, DateTime requestAtUtc,
        CancellationToken ct)
    {
        var latest = await actions.FindLatestProposalActionIdAsync(chat.Id, ct);
        if (latest is not { } id || await actions.FindAsync(chat.Inbox, chat.Id, id, ct) is not
            { SelectedButtonPosition: 1 } action || action.DecidedAtUtc >= requestAtUtc
            || WhatsAppAuthoringButtonPolicy.Open(action) is not { } proposal || proposal.RequestedByUserId != accountId
            || proposal.Draft.ValueKind != JsonValueKind.Object) return null;
        return new(id, new(proposal.Kind, proposal.Draft));
    }
}

internal sealed record WhatsAppAuthoringContinuation(Guid ActionId, ConversationAuthoringContinuation Draft);

internal sealed record WhatsAppAuthoringRequest(ConversationTurn Turn, ConversationTurnMessage Trigger, Guid AccountId,
    WhatsAppChat Chat, WhatsAppAuthoringContinuation? Previous, WhatsAppPreparedAuthoringInput? Document = null,
    RunWhatsAppAssistantTurn? Burst = null, Guid? ClarificationActionId = null)
{
    public override string ToString() => nameof(WhatsAppAuthoringRequest);
}
