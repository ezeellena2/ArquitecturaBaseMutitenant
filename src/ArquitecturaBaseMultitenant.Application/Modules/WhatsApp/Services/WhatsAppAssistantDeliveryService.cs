using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Revalida el turno bajo bloqueo inmediatamente antes de comenzar el envío externo.</summary>
internal sealed class WhatsAppAssistantDeliveryService(IWhatsAppAssistantActionRepository actions, IWhatsAppChatRepository chats,
    WhatsAppLinkedDeliveryGuard linked,
    WhatsAppAssistantTurnPolicy policy, WhatsAppAppOnlyFormGuard appOnlyForms, WhatsAppDocumentMenuGuard menus,
    WhatsAppResponseMenuGuard responses,
    IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAssistantDeliveryService> logger)
    : IWhatsAppAssistantDeliveryService
{
    public Task<Result<bool>> BeginAsync(Guid outboxMessageId, WhatsAppOutboundMessage message, Guid? sendingChannelId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<bool>(logger, clock, "BeginWhatsAppAssistantDelivery", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                if (await actions.GetDeliveryForUpdateAsync(outboxMessageId, token) is not { } action ||
                    await chats.GetByIdForUpdateAsync(action.ChatId, token) is not { } chat) return false;

                if (WhatsAppLinkedDeliveryGuard.IsPerson(action)) return await BeginPersonAsync(action, chat, message, sendingChannelId, token);

                var isProposal = action.ProposalId is not null || action.Kind == nameof(ConversationActionKind.ProposeAuthoring);
                var allowed = isProposal
                    ? await linked.CanSendProposalAsync(action, chat, message, sendingChannelId, token)
                    : await policy.CanRunAsync(token) && await appOnlyForms.CanSendAsync(action, chat, message, token);
                var details = WhatsAppAssistantActionDetails.Read(action.Details);
                if (allowed && details?.DocumentMenu is { } menu)
                    allowed = await menus.CanDeliverAsync(chat, action, menu, sendingChannelId, message, details.Text, token);
                if (allowed && details?.ResponseMenu is { } response)
                    allowed = await responses.CanDeliverAsync(chat, action, response, sendingChannelId, message, details.Text, token);
                var nowUtc = clock.GetUtcNow().UtcDateTime;
                // Una propuesta siempre tiene los dos plazos sellados. La espera de los bloqueos puede agotarlos.
                var onTime = message.ReplyExpiresAtUtc > nowUtc && message.DeliveryExpiresAtUtc > nowUtc;
                if (!onTime && IsExpiredMenu(details, action, message, nowUtc)) return false;
                if (isProposal && (!allowed || !onTime))
                {
                    action.TryConsolidate(nowUtc);
                    return false;
                }

                return allowed && chat.IsWindowOpen(nowUtc) &&
                    (chat.AttentionMode == WhatsAppAttentionMode.Assistant || chat.NeedsPersonAtUtc == action.DecidedAtUtc) &&
                    action.MarkProviderAttempt(nowUtc);
            }, CommitPolicy.OnSuccess, ct));

    // Los flujos usan el vencimiento de respuesta, sin el plazo adicional de una salida de texto.
    private static bool IsExpiredMenu(WhatsAppAssistantActionDetails? details, WhatsAppAssistantAction action,
        WhatsAppOutboundMessage message, DateTime nowUtc) =>
        details?.DocumentMenu is not null || details?.ResponseMenu is not null &&
        !(action.Kind == nameof(ConversationActionKind.OfferForm) && message.DeliveryExpiresAtUtc is null &&
            message.ReplyExpiresAtUtc > nowUtc);

    private async Task<bool> BeginPersonAsync(WhatsAppAssistantAction action, WhatsAppChat chat, WhatsAppOutboundMessage message,
        Guid? sendingChannelId, CancellationToken ct) =>
        (WhatsAppLinkedDeliveryGuard.IsRefusal(action) ? await policy.CanReplyAsync(ct) : await policy.CanRunAsync(ct))
        && await linked.CanSendPersonAsync(action, chat, message, sendingChannelId, ct)
        && action.MarkProviderAttempt(clock.GetUtcNow().UtcDateTime);
}
