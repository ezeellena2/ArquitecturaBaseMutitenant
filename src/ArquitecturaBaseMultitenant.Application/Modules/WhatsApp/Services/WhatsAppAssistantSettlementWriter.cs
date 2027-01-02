using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

/// <summary>Consolida el intento fallido y devuelve el cupo cuando no llegó a salir. Con el envío terminado, sigue lo que lo esperaba.</summary>
internal sealed class WhatsAppAssistantSettlementWriter(ITenantContext tenant, IWhatsAppAssistantActionRepository actions,
    IWhatsAppChatRepository chats, WhatsAppAssistantCounterGuard counter, WhatsAppAssistantTurnIssuer turns,
    WhatsAppPersonHandoffWriter people, WhatsAppPausedReplyWriter paused, TimeProvider clock)
{
    internal async Task RecordAsync(Guid outboxMessageId, bool expired, CancellationToken ct)
    {
        if (tenant.TenantId is null || await actions.GetDeliveryForUpdateAsync(outboxMessageId, ct) is not { } action) return;
        var failed = expired || await actions.IsTerminalFailureAsync(outboxMessageId, ct);
        await people.RequestAsync(action, failed, ct);
        if (!failed) return;

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (!action.TryConsolidate(nowUtc)) return;
        // El fallo de transporte no habilita otro envío ni una derivación, aun si el proveedor llegó a recibirlo.
        if (action.TryReleaseQuota(nowUtc))
            await counter.ReleaseAsync(new(new((WindowQuotaPurpose)action.QuotaPurpose!.Value, action.QuotaWindowKey!, action.QuotaSubjectHash!), 1), ct);
    }

    internal Task RestorePausedAsync(WhatsAppChatMessage outbound, Guid outboxMessageId, CancellationToken ct) =>
        paused.RestoreAsync(outbound, outboxMessageId, ct);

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
