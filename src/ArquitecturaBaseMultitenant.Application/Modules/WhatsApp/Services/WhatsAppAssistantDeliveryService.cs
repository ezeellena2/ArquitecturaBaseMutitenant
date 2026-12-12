using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantDeliveryService(IWhatsAppAssistantActionRepository actions, IWhatsAppChatRepository chats,
    WhatsAppAssistantTurnPolicy policy, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<WhatsAppAssistantDeliveryService> logger)
    : IWhatsAppAssistantDeliveryService
{
    public Task<Result<bool>> BeginAsync(Guid outboxMessageId, CancellationToken ct) =>
        OperationLog.RunQuietAsync<bool>(logger, clock, "BeginWhatsAppAssistantDelivery", () =>
            unitOfWork.ExecuteInTransactionAsync<Result<bool>>(async token =>
            {
                if (!await policy.CanRunAsync(token) ||
                    await actions.GetDeliveryForUpdateAsync(outboxMessageId, token) is not { } action ||
                    await chats.GetByIdForUpdateAsync(action.ChatId, token) is not { } chat) return false;

                var nowUtc = clock.GetUtcNow().UtcDateTime;
                return chat.IsWindowOpen(nowUtc) &&
                    (chat.AttentionMode == WhatsAppAttentionMode.Assistant || chat.NeedsPersonAtUtc == action.DecidedAtUtc) &&
                    action.MarkProviderAttempt(nowUtc);
            }, CommitPolicy.OnSuccess, ct));
}
