using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>Lee las sesiones de formularios de la organización del claim, sin seguimiento y por su clave primaria (E15, B7).</summary>
internal sealed class WhatsAppFlowSessionReader(ApplicationDbContext context, ITenantContext tenantContext) : IWhatsAppFlowSessionReader
{
    public Task<WhatsAppFlowSessionOriginRow?> FindOriginAsync(Guid sessionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<WhatsAppFlowSession>().AsNoTracking()
            .Where(session => session.TenantId == tenantId && session.Id == sessionId)
            .Select(session => new WhatsAppFlowSessionOriginRow(session.ConversationId, session.Inbox, session.SentByUserId,
                session.SentAtUtc)
            {
                SentByAssistant = session.SentByAssistant,
                SentByAgentId = session.SentByAgentId,
                ProtectedPrefill = session.ProtectedPrefill,
                LocationState = session.LocationState,
                LocationResolvedAtUtc = session.LocationState == null ? null : context.Set<WhatsAppChatMessage>()
                    .Where(message => message.TenantId == tenantId && message.FlowSessionId == session.Id
                        && message.Direction == WhatsAppMessageDirection.Inbound
                        && (message.Kind == WhatsAppChatMessageKind.Location || message.Kind == WhatsAppChatMessageKind.Event))
                    .Min(message => (DateTime?)message.CreatedAtUtc),
            })
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowOpenSessionsRow>> ListOpenSessionsAsync(IReadOnlyCollection<Guid> bindingIds, DateTime nowUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        if (bindingIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var ids = bindingIds.Distinct().ToArray();
        var chats = context.Set<WhatsAppChat>().AsNoTracking();
        var contacts = context.Set<WhatsAppContact>().AsNoTracking();
        // Una respuesta todavía en la cola de entrada no sabe de qué sesión es (el flow_token viaja cifrado): cuenta la del mismo número
        // y contacto recibida antes del vencimiento. Sin cota inferior: ante la duda se espera, nunca se depreca una sesión viva. Una que
        // agotó sus intentos (sin próximo intento) ya no se va a procesar y no cuenta: si no, frenaría para siempre a todo formulario
        // que después se le mande a ese contacto.
        var queuedReplies = context.Set<WhatsAppMessage>().AsNoTracking()
            .Where(message => message.Direction == WhatsAppMessageDirection.Inbound
                && message.ProcessedAtUtc == null
                && message.NextAttemptAtUtc != null
                && message.ProtectedFlowResponse != null);

        return await context.Set<WhatsAppFlowSession>().AsNoTracking()
            .Where(session => session.TenantId == tenantId
                && ids.Contains(session.BindingId)
                && (session.State == WhatsAppFlowSessionState.Receiving
                    || session.State == WhatsAppFlowSessionState.Pending && (session.ExpiresAtUtc > nowUtc
                    || session.ResponseMessageId != null
                    || chats.Any(chat => chat.Id == session.ConversationId
                        && queuedReplies.Any(message => message.ChannelId == chat.ChannelId
                            && message.OccurredAtUtc <= session.ExpiresAtUtc
                            && contacts.Any(contact => contact.Id == message.ContactId && contact.WaId == chat.WaId))))))
            .GroupBy(session => session.BindingId)
            .Select(group => new WhatsAppFlowOpenSessionsRow(group.Key, group.Max(session => session.ExpiresAtUtc), group.Count()))
            .ToListAsync(ct);
    }
}
