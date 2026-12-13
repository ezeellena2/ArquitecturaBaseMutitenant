using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppSuggestionWriter(IWhatsAppAssistantActionRepository actions, WhatsAppAssistantFormOfferIssuer offers,
    IEnumerable<IStructuredDocumentOfferSource> documentSources)
{
    internal void SaveDocument(Guid chatId, StructuredDocumentOffer document, DateTime nowUtc, bool alreadySent,
        WhatsAppAssistantFormOfferReceipt? receipt = null)
    {
        var details = new WhatsAppAssistantActionDetails(null, null, null)
        {
            FormSuggestion = new(document.VersionId, document.Name, StructuredSuggestionMode.Always, document.Prefill)
            {
                VersionNumber = document.VersionNumber,
                PrefillLabels = document.PrefillLabels,
                SourceDocument = document.Source,
                Spreadsheet = document.Spreadsheet,
            },
        };
        var action = WhatsAppAssistantAction.SuggestForm(chatId, document.Source.DocumentId, 0, WhatsAppFormSuggestionKind.DocumentOperator,
            document.DefinitionId, details.Write(), nowUtc);
        if (receipt is { } sent) action.SealDocumentProposalDelivery(sent.MessageId, sent.OutboxMessageId);
        else if (alreadySent) action.TryConsolidate(nowUtc);
        actions.Add(action);
    }
    internal void Save(Guid chatId, StructuredRecordReceipt receipt, DateTime nowUtc)
    {
        for (var index = 0; index < receipt.Suggestions.Count; index++)
        {
            var suggestion = receipt.Suggestions[index];
            if (string.IsNullOrWhiteSpace(suggestion.Name)) continue;

            var details = new WhatsAppAssistantActionDetails(null, null, null)
            {
                FormSuggestion = new WhatsAppFormSuggestionPayload(suggestion.VersionId, suggestion.Name, suggestion.Mode, suggestion.Prefill)
                {
                    VersionNumber = suggestion.VersionNumber,
                    PrefillLabels = suggestion.PrefillLabels,
                },
            };
            actions.Add(WhatsAppAssistantAction.SuggestForm(chatId, receipt.RecordId, index, WhatsAppFormSuggestionKind.For(suggestion.Mode),
                suggestion.DefinitionId, details.Write(), nowUtc));
        }
    }

    internal async Task<Result<WhatsAppLockedSuggestion>> LockAsync(Guid chatId, Guid suggestionId, StructuredSuggestionMode mode,
        DateTime nowUtc, CancellationToken ct, bool includeAssistant = false)
    {
        var action = await actions.GetForUpdateAsync(chatId, suggestionId, ct);
        if (action is { Kind: nameof(WhatsAppDocumentActionReasonKind.DocumentProposed), ConsolidatedAtUtc: not null })
            return WhatsAppErrors.SuggestionAlreadyHandled;
        if (action is not { State: WhatsAppAssistantActionState.Suggested, DefinitionId: { } definitionId }
            || (action.Kind != WhatsAppFormSuggestionKind.For(mode)
                && !(includeAssistant && action.Kind == WhatsAppFormSuggestionKind.Assistant)
                && !(mode == StructuredSuggestionMode.Always && action.Kind == WhatsAppFormSuggestionKind.DocumentOperator))
            || action.DecidedAtUtc <= nowUtc - WhatsAppChatBase.Window)
            return WhatsAppErrors.ConversationNotFound;
        if (action.ConsolidatedAtUtc is not null) return WhatsAppErrors.SuggestionAlreadyHandled;
        if (WhatsAppAssistantActionDetails.Read(action.Details)?.FormSuggestion is not { } payload)
            return WhatsAppErrors.ConversationNotFound;
        if (payload.SourceDocument is not null ? payload.Mode != StructuredSuggestionMode.Always
            : action.Kind != WhatsAppFormSuggestionKind.For(payload.Mode)) return WhatsAppErrors.ConversationNotFound;
        return new WhatsAppLockedSuggestion(action, definitionId, payload);
    }

    internal async Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAssistantAsync(WhatsAppChat chat, Guid suggestionId,
        Guid definitionId, Guid versionId, DateTime nowUtc, Guid? agentId, CancellationToken ct)
    {
        var locked = await LockAsync(chat.Id, suggestionId, StructuredSuggestionMode.Assistant, nowUtc, ct);
        if (locked.IsFailure) return locked.Error;
        var available = locked.Value;
        if (available.DefinitionId != definitionId || available.Payload.VersionId != versionId) return WhatsAppErrors.ChatFormUnavailable;
        var issued = await offers.IssueAssistantAsync(chat, definitionId, versionId, available.Payload.Prefill, available.Action.TurnId,
            agentId, ct);
        if (issued.IsSuccess) available.Action.TryConsolidate(nowUtc);
        return issued;
    }

    internal async Task<Result> DismissOperatorAsync(WhatsAppLockedSuggestion available, StructuredRecipientKind recipientKind,
        DateTime nowUtc, CancellationToken ct)
    {
        if (await offers.HasReplacementVersionAsync(available.DefinitionId, available.Payload.VersionId, recipientKind, ct))
            return WhatsAppErrors.SuggestionVersionChanged(available.Payload.Name);
        available.Action.TryConsolidate(nowUtc);
        return Result.Success();
    }

    internal async Task<Result<SendWhatsAppFormResponse>> IssueOperatorAsync(WhatsAppLockedFormSend chat, WhatsAppLockedSuggestion available,
        IReadOnlyList<Guid>? fieldIds, DateTime nowUtc, CancellationToken ct)
    {
        StructuredDocumentOffer? document = null;
        if (available.Payload.SourceDocument is { } reference)
        {
            var documents = documentSources.SingleOrDefault();
            if (documents is null || await documents.LockDocumentOfferAsync(reference, chat.Chat.ChannelId, chat.Chat.Id, ct) is not { } current
                || current.DefinitionId != available.DefinitionId || current.VersionId != available.Payload.VersionId)
                return WhatsAppErrors.ChatFormUnavailable;
            document = current with { Spreadsheet = available.Payload.Spreadsheet };
        }

        var prefill = document?.Prefill ?? available.Payload.Prefill;
        if (fieldIds is not null)
        {
            if (fieldIds.Count > prefill.Count) return WhatsAppErrors.SuggestionInvalidSelection;
            var requested = fieldIds.ToHashSet();
            prefill = [.. prefill.Where(value => requested.Contains(value.FieldId))];
            if (prefill.Count != fieldIds.Count) return WhatsAppErrors.SuggestionInvalidSelection;
        }

        var issued = await offers.IssueOperatorSuggestionAsync(chat, available.DefinitionId, available.Payload.VersionId,
            available.Payload.Name, prefill, document is null ? available.Action.TurnId : null, ct, document);
        if (issued.IsSuccess)
        {
            if (document is not null && issued.Value.OutboxMessageId is { } outboxId)
                available.Action.SealDocumentProposalDelivery(issued.Value.MessageId, outboxId);
            available.Action.TryConsolidate(nowUtc);
        }
        return issued;
    }
}

internal sealed record WhatsAppLockedSuggestion(WhatsAppAssistantAction Action, Guid DefinitionId, WhatsAppFormSuggestionPayload Payload)
{
    public override string ToString() => nameof(WhatsAppLockedSuggestion);
}
