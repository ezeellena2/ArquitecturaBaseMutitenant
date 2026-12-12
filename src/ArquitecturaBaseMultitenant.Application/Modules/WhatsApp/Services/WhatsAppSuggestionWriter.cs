using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppSuggestionWriter(IWhatsAppAssistantActionRepository actions, WhatsAppAssistantFormOfferIssuer offers)
{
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
        if (action is not { State: WhatsAppAssistantActionState.Suggested, DefinitionId: { } definitionId }
            || (action.Kind != WhatsAppFormSuggestionKind.For(mode) && !(includeAssistant && action.Kind == WhatsAppFormSuggestionKind.Assistant))
            || action.DecidedAtUtc <= nowUtc - WhatsAppChatBase.Window)
            return WhatsAppErrors.ConversationNotFound;
        if (action.ConsolidatedAtUtc is not null) return WhatsAppErrors.SuggestionAlreadyHandled;
        if (WhatsAppAssistantActionDetails.Read(action.Details)?.FormSuggestion is not { } payload || action.Kind != WhatsAppFormSuggestionKind.For(payload.Mode))
            return WhatsAppErrors.ConversationNotFound;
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
        var prefill = available.Payload.Prefill;
        if (fieldIds is not null)
        {
            if (fieldIds.Count > prefill.Count) return WhatsAppErrors.SuggestionInvalidSelection;
            var requested = fieldIds.ToHashSet();
            prefill = [.. prefill.Where(value => requested.Contains(value.FieldId))];
            if (prefill.Count != fieldIds.Count) return WhatsAppErrors.SuggestionInvalidSelection;
        }

        var issued = await offers.IssueOperatorSuggestionAsync(chat, available.DefinitionId, available.Payload.VersionId,
            available.Payload.Name, prefill, available.Action.TurnId, ct);
        if (issued.IsSuccess) available.Action.TryConsolidate(nowUtc);
        return issued;
    }
}

internal sealed record WhatsAppLockedSuggestion(WhatsAppAssistantAction Action, Guid DefinitionId, WhatsAppFormSuggestionPayload Payload)
{
    public override string ToString() => nameof(WhatsAppLockedSuggestion);
}
