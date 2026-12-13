using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Resources;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppDocumentOfferIssuer(WhatsAppFormActionNoticeIssuer originLocks,
    IWhatsAppAssistantActionRepository actions, WhatsAppAssistantFormOfferIssuer offers, WhatsAppSuggestionWriter suggestions,
    WhatsAppLiveNoticeIssuer notices, WhatsAppHandoffWriter handoff, WhatsAppRecipientCultureResolver cultures,
    IPlatformTenantFeatureAvailability features, TimeProvider clock)
{
    internal async Task<bool> LockAsync(StructuredDocumentOrigin origin, CancellationToken ct) =>
        await originLocks.LockDocumentOriginAsync(origin, ct, requireAssistant: false) is not null;

    internal Task<bool> HasOfferAsync(Guid chatId, Guid documentId, CancellationToken ct) =>
        actions.HasDocumentOfferAsync(chatId, documentId, ct);

    internal async Task<Result> IssueAsync(StructuredDocumentOffer document, CancellationToken ct)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await originLocks.LockDocumentOriginAsync(document.Origin, ct, requireAssistant: false) is not { } chat
            || await HasOfferAsync(chat.Id, document.Source.DocumentId, ct)) return Result.Success();

        if (chat.AttentionMode != WhatsAppAttentionMode.Assistant || !await features.IsBusinessModuleEnabledAsync(chat.TenantId, "assistant", ct))
        {
            if (!chat.IsWindowOpen(nowUtc)) return Result.Success();
            suggestions.SaveDocument(chat.Id, document, nowUtc, alreadySent: false);
            await notices.ChatAsync(chat, ct);
            return Result.Success();
        }

        var issued = await offers.IssueDocumentAsync(chat, document, ct);
        if (issued.IsFailure)
        {
            var culture = await cultures.ResolveAsync(chat.Inbox, chat.MemberUserId, chat.WaId, ct);
            var text = WhatsAppTexts.Get("Flow.DocumentOfferNeedsReview", culture);
            await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed, text, nowUtc, ct);
        }
        suggestions.SaveDocument(chat.Id, document, nowUtc, alreadySent: true, receipt: issued.IsSuccess ? issued.Value : null);
        return Result.Success();
    }
}
