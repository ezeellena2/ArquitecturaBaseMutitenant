using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Consolida el intento fallido y devuelve el cupo cuando no llegó a salir.</summary>
internal sealed class WhatsAppAssistantSettlementWriter(ITenantContext tenant, IWhatsAppAssistantActionRepository actions,
    IWhatsAppChatRepository chats, WhatsAppAssistantCounterGuard counter, IConversationAgentReader settings,
    WhatsAppHandoffWriter handoff, WhatsAppAssistantTurnIssuer turns, TimeProvider clock)
{
    internal async Task RecordAsync(Guid outboxMessageId, bool expired, CancellationToken ct)
    {
        if (tenant.TenantId is null || await actions.GetDeliveryForUpdateAsync(outboxMessageId, ct) is not { } action ||
            !expired && !await actions.IsTerminalFailureAsync(outboxMessageId, ct)) return;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!action.TryConsolidate(nowUtc)) return;
        if (action.TryReleaseQuota(nowUtc))
            await counter.ReleaseAsync(new(new((WindowQuotaPurpose)action.QuotaPurpose!.Value, action.QuotaWindowKey!, action.QuotaSubjectHash!), 1), ct);

        if (Models.WhatsAppAssistantActionDetails.Read(action.Details)?.DocumentMenu is not null) return;
        if (await chats.GetByIdForUpdateAsync(action.ChatId, ct) is not { AttentionMode: WhatsAppAttentionMode.Assistant } chat ||
            chat.LastInboundAtUtc > action.DecidedAtUtc) return;
        var config = await settings.GetRuntimeAsync(action.AgentId, ct);
        await handoff.WriteAsync(chat, WhatsAppNeedsPersonReason.AssistantFailed,
            config.IsSuccess ? config.Value.Profile?.HandoffMessage : null, nowUtc, ct);
    }

    /// <summary>
    /// El menú de equipos que el chat espera no salió (falló o se descartó en la cola, E24): deja de esperar y el último
    /// mensaje de la persona, el que lo disparó o el que pidió el recordatorio, lo contesta el asistente principal. Bajo el lock
    /// de la entrada de ese chat, así no se cruza con un mensaje que llega a la vez.
    /// </summary>
    internal async Task RecordMenuAsync(WhatsAppChatMessage outbound, CancellationToken ct)
    {
        // El menú lo manda el bot: sin autor y como texto. Lo demás no se consulta.
        if (tenant.TenantId is not { } organizationId || outbound.OutboxMessageId is not { } menuId || outbound.AuthorUserId is not null ||
            outbound.Kind != WhatsAppChatMessageKind.Text ||
            await chats.FindForAssistantTurnAsync(outbound.ChatId, ct) is not { } found || found.AssistantTeamMenuOutboxId != menuId) return;
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (await chats.HasAvailableAssistantMenuAsync(menuId, nowUtc, ct)) return;
        await chats.LockAsync(found.ChannelId, found.WaId, ct);
        if (await chats.GetByIdForUpdateAsync(found.Id, ct) is not { } chat || chat.AssistantTeamMenuOutboxId != menuId) return;
        chat.CompleteAssistantTeamMenu();
        if (await chats.GetLastInboundAsync(chat.Id, ct) is { } inbound && inbound.CreatedAtUtc == chat.LastInboundAtUtc)
            await turns.ScheduleAsync(organizationId, chat, inbound, nowUtc, ct);
    }
}
