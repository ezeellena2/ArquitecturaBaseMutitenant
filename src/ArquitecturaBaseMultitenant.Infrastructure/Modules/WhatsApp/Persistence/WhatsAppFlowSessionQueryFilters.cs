using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

/// <summary>La misma entrada pendiente protege el retiro del Flow y la limpieza de la oferta.</summary>
internal static class WhatsAppFlowSessionQueryFilters
{
    internal static IQueryable<WhatsAppFlowSession> Open(ApplicationDbContext context, Guid tenantId, DateTime nowUtc) =>
        Sessions(context, tenantId, nowUtc, cleanup: false);

    /// <summary>
    /// Las que quedan abiertas sin contar esa respuesta, que se está cerrando en esta misma transacción y todavía no se escribió.
    /// </summary>
    internal static IQueryable<WhatsAppFlowSession> OpenWithout(ApplicationDbContext context, Guid tenantId, DateTime nowUtc, Guid closingMessageId)
    {
        var closing = context.Set<WhatsAppMessage>().Where(message => message.Id == closingMessageId).Select(message => message.Wamid);
        return Sessions(context, tenantId, nowUtc, cleanup: false, closingMessageId).Where(session => session.ResponseMessageId == null
            || !context.Set<WhatsAppChatMessage>().Any(reply => reply.TenantId == tenantId && reply.Id == session.ResponseMessageId
                && closing.Contains(reply.Wamid)));
    }

    internal static IQueryable<WhatsAppFlowSession> ExpiredOffers(ApplicationDbContext context, Guid tenantId, DateTime nowUtc) =>
        Sessions(context, tenantId, nowUtc, cleanup: true);

    internal static Task<Guid[]> LockBatchAsync(ApplicationDbContext context, Guid tenantId, Guid[] ids, CancellationToken ct)
    {
        // El webhook toma ExternalPhone exclusivo antes de guardar. Las limpiezas de sesiones distintas del
        // mismo número pueden compartirlo. Nunca esperar ese lock con la sesión tomada.
        var prefix = AdvisoryLockKeys.ExternalPhone(string.Empty);
        return context.Database.SqlQuery<Guid>($"""
            SELECT batch."Id" AS "Value" FROM (
                SELECT s."Id", c."WaId"
                FROM tenant."WhatsAppFlowSessions" s
                JOIN tenant."WhatsAppChats" c ON c."TenantId" = s."TenantId" AND c."Id" = s."ConversationId"
                WHERE s."TenantId" = {tenantId} AND s."Id" = ANY({ids})
                ORDER BY s."Id"
                FOR UPDATE OF s SKIP LOCKED
            ) batch
            WHERE pg_try_advisory_xact_lock_shared(hashtextextended({prefix} || batch."WaId", 0))
            """).ToArrayAsync(ct);
    }

    private static IQueryable<WhatsAppFlowSession> Sessions(ApplicationDbContext context, Guid tenantId, DateTime nowUtc, bool cleanup,
        Guid? closingMessageId = null)
    {
        var queued = context.Set<WhatsAppMessage>().Where(message => message.Direction == WhatsAppMessageDirection.Inbound
            && message.EventType == WhatsAppMessage.InboundEventType && message.ProcessedAtUtc == null
            && message.NextAttemptAtUtc != null && message.ProtectedFlowResponse != null);
        if (closingMessageId is { } closing) queued = queued.Where(message => message.Id != closing);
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
