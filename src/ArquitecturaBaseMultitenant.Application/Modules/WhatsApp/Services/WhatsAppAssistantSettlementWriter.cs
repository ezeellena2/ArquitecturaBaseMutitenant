using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAssistantSettlementWriter(ITenantContext tenant, IWhatsAppAssistantActionRepository actions,
    IWhatsAppChatRepository chats, WhatsAppAssistantCounterGuard counter, IConversationAgentReader settings,
    WhatsAppHandoffWriter handoff, TimeProvider clock)
{
    internal async Task RecordAsync(Guid outboxMessageId, bool expired, CancellationToken ct)
    {
        if (tenant.TenantId is null || await actions.GetDeliveryForUpdateAsync(outboxMessageId, ct) is not { } action ||
            !expired && !await actions.IsTerminalFailureAsync(outboxMessageId, ct)) return;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!action.TryConsolidate(nowUtc)) return;
        if (action.TryReleaseQuota(nowUtc))
            await counter.ReleaseAsync(new(new((WindowQuotaPurpose)action.QuotaPurpose!.Value, action.QuotaWindowKey!, action.QuotaSubjectHash!), 1), ct);

        if (await chats.GetByIdForUpdateAsync(action.ChatId, ct) is not { AttentionMode: WhatsAppAttentionMode.Assistant } chat ||
            chat.LastInboundAtUtc > action.DecidedAtUtc) return;
        var config = await settings.GetRuntimeAsync(action.AgentId, ct);
        await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed,
            config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, ct);
    }
}
