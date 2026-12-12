using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantButtonWriter(IWhatsAppAssistantActionRepository actions, IWhatsAppAssistantFormOfferIssuer forms,
    IConversationAgentReader settings, WhatsAppModulePolicy modules, WhatsAppHandoffWriter handoff)
{
    internal async Task<bool> ShouldScheduleAsync(WhatsAppChat chat, Guid sourceMessageId, string? replyId, DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppAssistantButtonPayload.TryRead(replyId, out var actionId, out var position)) return true;
        if (chat.AttentionMode != WhatsAppAttentionMode.Assistant || !chat.IsWindowOpen(nowUtc) || !await modules.IsAssistantCurrentEnabledAsync(ct) ||
            await actions.GetForUpdateAsync(chat.Id, actionId, ct) is not { } question ||
            WhatsAppAssistantActionDetails.Read(question.Details)?.Buttons is not { } buttons || position >= buttons.Count ||
            !question.TrySelectButton(position)) return false;

        if (buttons[position] is not { DefinitionId: { } definitionId, VersionId: { } versionId }) return true;
        var issued = await forms.IssueAsync(chat, definitionId, versionId, [], ct);
        if (issued.IsFailure)
        {
            var config = await settings.GetRuntimeAsync(ct);
            await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed,
                config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, ct);
            return false;
        }

        var action = WhatsAppAssistantAction.Decide(chat.Id, sourceMessageId, 0, nameof(ConversationActionKind.OfferForm),
            question.CaseId, definitionId, null, nowUtc);
        action.SealDelivery(issued.Value.MessageId, issued.Value.OutboxMessageId);
        // La pregunta ya pagó la oferta, con su ventana y límite originales. Elegir no reserva otro lugar.
        actions.Add(action);
        return false;
    }
}
