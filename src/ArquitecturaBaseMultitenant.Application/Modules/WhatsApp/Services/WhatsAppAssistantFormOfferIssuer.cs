using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Revalida la propuesta sobre la conversación bloqueada y encola el Flow sin abrir otra unidad de trabajo.</summary>
internal sealed class WhatsAppAssistantFormOfferIssuer(
    IStructuredFormSource forms,
    IWhatsAppFlowBindingReader bindings,
    WhatsAppFormSendPolicy policy,
    WhatsAppFormIssuer issuer,
    WhatsAppRecipientCultureResolver cultures) : IWhatsAppAssistantFormOfferIssuer
{
    public Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, Guid? agentId, CancellationToken ct) =>
        IssueAssistantAsync(lockedChat, definitionId, versionId, prefill, suggestedByRecordId: null, agentId, ct);

    internal async Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAssistantAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, Guid? suggestedByRecordId, Guid? agentId, CancellationToken ct)
    {
        var verified = await policy.VerifyAssistantOfferAsync(lockedChat, ct);
        if (verified.IsFailure) return verified.Error;

        var offer = await ResolveAsync(lockedChat, verified.Value, definitionId, versionId, suggestedByRecordId is null, ct);
        if (offer.IsFailure) return offer.Error;
        return await issuer.OfferByAssistantAsync(lockedChat, verified.Value, offer.Value.Form, offer.Value.Binding,
            offer.Value.Culture, offer.Value.Body, prefill, suggestedByRecordId, agentId, ct);
    }

    internal async Task<Result<SendWhatsAppFormResponse>> IssueOperatorSuggestionAsync(WhatsAppLockedFormSend locked, Guid definitionId, Guid versionId,
        string formName, IReadOnlyList<StructuredCapturedValue> prefill, Guid suggestedByRecordId, CancellationToken ct)
    {
        var offer = await ResolveAsync(locked.Chat, locked.Verified, definitionId, versionId, requireOfferWhen: false, ct);
        if (offer.IsFailure)
        {
            if (offer.Error.Code == WhatsAppErrors.ChatFormUnavailableCode &&
                await HasReplacementVersionAsync(definitionId, versionId, locked.Verified.Recipient.Kind, ct))
                return WhatsAppErrors.SuggestionVersionChanged(formName);
            return offer.Error;
        }
        return await issuer.OfferByOperatorAsync(locked, offer.Value.Form, offer.Value.Binding, offer.Value.Culture, offer.Value.Body,
            prefill, suggestedByRecordId, ct);
    }

    internal Task<bool> HasReplacementVersionAsync(Guid definitionId, Guid versionId, StructuredRecipientKind recipientKind, CancellationToken ct) =>
        forms.HasReplacementSuggestionVersionAsync(definitionId, versionId, recipientKind, ct);

    private async Task<Result<ResolvedOffer>> ResolveAsync(WhatsAppChat chat, WhatsAppVerifiedFormSend verified, Guid definitionId,
        Guid versionId, bool requireOfferWhen, CancellationToken ct)
    {
        var sendable = await forms.FindSendableByVersionAsync(verified.Recipient, versionId, ct);
        if (sendable is null || sendable.Version.DefinitionId != definitionId || sendable.Version.AppOnly
            || sendable.Version.PublishedWithoutNumber || requireOfferWhen && string.IsNullOrWhiteSpace(sendable.OfferWhen)
            || sendable.Problems.Count != 0)
            return WhatsAppErrors.ChatFormUnavailable;

        var binding = await bindings.FindPublishedAsync(versionId, verified.Channel.WabaId, ct);
        if (binding is null) return WhatsAppErrors.FlowNotPublishedForNumber;

        var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
        var body = WhatsAppTexts.Get("Flow.AssistantOffer", culture).Replace("{0}", sendable.Version.Name, StringComparison.Ordinal);
        return new ResolvedOffer(sendable, binding, culture, body);
    }

    private sealed record ResolvedOffer(StructuredSendableForm Form, WhatsAppFlowBindingRow Binding, string Culture, string Body);
}
