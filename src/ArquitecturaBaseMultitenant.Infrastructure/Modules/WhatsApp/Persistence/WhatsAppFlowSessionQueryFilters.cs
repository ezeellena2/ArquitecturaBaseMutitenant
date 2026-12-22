using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>La misma entrada pendiente protege el retiro del Flow y la limpieza de la oferta.</summary>
internal static class WhatsAppFlowSessionQueryFilters
{
    internal static IQueryable<WhatsAppFlowSession> Open(ApplicationDbContext context, Guid tenantId, DateTime nowUtc) =>
        Sessions(context, tenantId, nowUtc, cleanup: false);

    internal static IQueryable<WhatsAppFlowSession> ExpiredOffers(ApplicationDbContext context, Guid tenantId, DateTime nowUtc) =>
        Sessions(context, tenantId, nowUtc, cleanup: true);

    private static IQueryable<WhatsAppFlowSession> Sessions(ApplicationDbContext context, Guid tenantId, DateTime nowUtc, bool cleanup)
    {
        var queued = context.Set<WhatsAppMessage>().Where(message => message.Direction == WhatsAppMessageDirection.Inbound
            && message.EventType == WhatsAppMessage.InboundEventType && message.ProcessedAtUtc == null
            && message.NextAttemptAtUtc != null && message.ProtectedFlowResponse != null);
        var contacts = context.Set<WhatsAppContact>();
        var replies = context.Set<WhatsAppChatMessage>();
        // Hasta descifrar el token sólo conocemos canal, contacto y hora firmada. Una vez asociada,
        // ResponseMessageId identifica la fila del chat y Wamid su entrada, incluso si sigue en reintento.
        var rows = from s in context.Set<WhatsAppFlowSession>()
                   join chat in context.Set<WhatsAppChat>() on new { s.TenantId, Id = s.ConversationId } equals new { chat.TenantId, chat.Id }
                   where s.TenantId == tenantId
                   let pending = queued.Any(m => m.ChannelId == chat.ChannelId &&
                       (s.ResponseMessageId == null
                           ? m.OccurredAtUtc <= s.ExpiresAtUtc && contacts.Any(c => c.Id == m.ContactId && c.WaId == chat.WaId)
                           : replies.Any(r => r.TenantId == tenantId && r.Id == s.ResponseMessageId
                               && r.ChatId == chat.Id && r.Wamid == m.Wamid)))
                   select new { Session = s, Pending = pending };

        if (cleanup)
            return rows.Where(r => (r.Session.ProtectedOffer != null || r.Session.ProtectedLocation != null)
                    && r.Session.State != WhatsAppFlowSessionState.Receiving
                    && (r.Session.State != WhatsAppFlowSessionState.Pending || r.Session.ExpiresAtUtc <= nowUtc && !r.Pending))
                .Select(r => r.Session);

        return rows.Where(r => r.Session.State == WhatsAppFlowSessionState.Receiving
                || r.Session.State == WhatsAppFlowSessionState.Pending
                    && (r.Session.ExpiresAtUtc > nowUtc || r.Session.ResponseMessageId != null || r.Pending))
            .Select(r => r.Session);
    }
}
