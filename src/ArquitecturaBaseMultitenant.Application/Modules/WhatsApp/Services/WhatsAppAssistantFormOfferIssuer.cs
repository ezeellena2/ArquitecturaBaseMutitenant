using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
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
    public async Task<Result<WhatsAppAssistantFormOfferReceipt>> IssueAsync(WhatsAppChat lockedChat, Guid definitionId, Guid versionId,
        IReadOnlyList<StructuredCapturedValue> prefill, CancellationToken ct)
    {
        var verified = await policy.VerifyAssistantOfferAsync(lockedChat, ct);
        if (verified.IsFailure) return verified.Error;

        var sendable = await forms.FindSendableByVersionAsync(verified.Value.Recipient, versionId, ct);
        if (sendable is null || sendable.Version.DefinitionId != definitionId || sendable.Version.AppOnly
            || sendable.Version.PublishedWithoutNumber || string.IsNullOrWhiteSpace(sendable.OfferWhen)
            || sendable.Problems.Count != 0)
            return WhatsAppErrors.ChatFormUnavailable;

        var binding = await bindings.FindPublishedAsync(versionId, verified.Value.Channel.WabaId, ct);
        if (binding is null) return WhatsAppErrors.FlowNotPublishedForNumber;

        var culture = await cultures.ResolveAsync(lockedChat.Inbox, lockedChat.MemberUserId, lockedChat.WaId, ct);
        var body = WhatsAppTexts.Get("Flow.AssistantOffer", culture).Replace("{0}", sendable.Version.Name, StringComparison.Ordinal);
        return await issuer.OfferByAssistantAsync(lockedChat, verified.Value, sendable, binding, culture, body, prefill, ct);
    }
}
