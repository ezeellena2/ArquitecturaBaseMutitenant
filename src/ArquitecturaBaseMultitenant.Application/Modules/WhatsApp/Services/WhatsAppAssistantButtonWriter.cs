using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantButtonWriter(IWhatsAppAssistantActionRepository actions, IWhatsAppAssistantFormOfferIssuer forms,
    IConversationAgentReader settings, WhatsAppModulePolicy modules, WhatsAppHandoffWriter handoff, WhatsAppAuthoringButtonWriter authoring)
{
    internal async Task<bool> TryAuthoringAsync(WhatsAppChat chat, WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out var id, out var position) ||
            await actions.GetForUpdateAsync(chat.Id, id, ct) is not { ProposalId: not null } question) return false;
        await WriteAuthoringAsync(chat, question, position, button, nowUtc, ct);
        return true;
    }

    internal async Task<bool> ShouldScheduleAsync(WhatsAppChat chat, Guid sourceMessageId, WhatsAppAuthoringButtonContext button,
        DateTime nowUtc, CancellationToken ct)
    {
        if (!WhatsAppAssistantButtonPayload.TryRead(button.ReplyId, out var actionId, out var position)) return true;
        if (await actions.GetForUpdateAsync(chat.Id, actionId, ct) is not { } question) return false;
        if (question.ProposalId is not null)
        {
            await WriteAuthoringAsync(chat, question, position, button, nowUtc, ct);
            return false;
        }

        if (chat.AttentionMode != WhatsAppAttentionMode.Assistant || !chat.IsWindowOpen(nowUtc) || !await modules.IsAssistantCurrentEnabledAsync(ct) ||
            WhatsAppAssistantActionDetails.Read(question.Details)?.Buttons is not { } buttons || position >= buttons.Count ||
            !question.TrySelectButton(position)) return false;

        if (buttons[position] is not { DefinitionId: { } definitionId, VersionId: { } versionId }) return true;
        if (question.AgentId is { } agentId &&
            await settings.ReadIdentitiesAsync([agentId], ct) is not [{ IsActive: true }]) return true;
        var issued = await forms.IssueAsync(chat, definitionId, versionId, [], question.AgentId, ct);
        if (issued.IsFailure)
        {
            var config = await settings.GetRuntimeAsync(question.AgentId, ct);
            await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed,
                config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, ct);
            return false;
        }

        var action = WhatsAppAssistantAction.Decide(chat.Id, sourceMessageId, 0, nameof(ConversationActionKind.OfferForm),
            question.CaseId, definitionId, null, nowUtc, question.AgentId);
        action.SealDelivery(issued.Value.MessageId, issued.Value.OutboxMessageId);
        // La pregunta ya pagó la oferta, con su ventana y límite originales. Elegir no reserva otro lugar.
        actions.Add(action);
        return false;
    }

    private async Task WriteAuthoringAsync(WhatsAppChat chat, WhatsAppAssistantAction question, int position,
        WhatsAppAuthoringButtonContext button, DateTime nowUtc, CancellationToken ct) =>
        await authoring.WriteAsync(chat, question, position, button, await modules.IsAssistantCurrentEnabledAsync(ct), nowUtc, ct);
}
