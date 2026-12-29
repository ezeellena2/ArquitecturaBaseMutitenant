using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Emite el formulario identificado en un documento o deja una sola explicación por adjunto si la oferta falla.</summary>
internal sealed class WhatsAppDocumentOfferIssuer(WhatsAppFormActionNoticeIssuer originLocks,
    IWhatsAppAssistantActionRepository actions, WhatsAppAssistantFormOfferIssuer offers, WhatsAppSuggestionWriter suggestions,
    WhatsAppLiveNoticeIssuer notices, WhatsAppGuidanceWriter guidance, IPlatformTenantFeatureAvailability features, TimeProvider clock)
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
            // Las filas de una misma planilla comparten el mensaje de origen, pero cada una conserva su sugerencia.
            var response = await guidance.WriteFailureAsync(chat, document.Origin.MessageId, WhatsAppGuidanceFailure.Document, nowUtc, ct);
            if (response.IsFailure) return response;
        }
        suggestions.SaveDocument(chat.Id, document, nowUtc, alreadySent: true, receipt: issued.IsSuccess ? issued.Value : null);
        return Result.Success();
    }
}
