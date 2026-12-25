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

    public Task<Guid?> FindDispatchSessionIdAsync(Guid outboxMessageId, Guid channelId, string waId, WhatsAppChatMessageKind kind,
        Guid? skipSessionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var outbound = context.Set<WhatsAppChatMessage>().AsNoTracking()
            .Where(message => message.TenantId == tenantId && message.Direction == WhatsAppMessageDirection.Outbound && message.Kind == kind);
        // Omitir no tiene otra fila de chat. Solo le corresponde el pedido de ubicación de esa misma sesión.
        outbound = skipSessionId is { } target
            ? outbound.Where(message => message.FlowSessionId == target)
            : outbound.Where(message => message.OutboxMessageId == outboxMessageId);
        return (from message in outbound
                join session in context.Set<WhatsAppFlowSession>().AsNoTracking() on message.FlowSessionId equals (Guid?)session.Id
                join chat in context.Set<WhatsAppChat>().AsNoTracking() on message.ChatId equals chat.Id
                where session.TenantId == tenantId && session.ConversationId == chat.Id && session.Inbox == chat.Inbox
                    && chat.TenantId == tenantId && chat.ChannelId == channelId && chat.WaId == waId
                select message.FlowSessionId).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppSentDocumentPrefillRow>> ListDocumentPrefillsAsync(
        Guid chatId, WhatsAppInbox inbox, IReadOnlyCollection<Guid> messageIds, DateTime cutoffUtc, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var ids = messageIds.ToArray();
        return await (
            from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
            join session in context.Set<WhatsAppFlowSession>().AsNoTracking()
                on new { message.TenantId, SessionId = message.FlowSessionId, ConversationId = message.ChatId }
                equals new { session.TenantId, SessionId = (Guid?)session.Id, session.ConversationId }
            where message.TenantId == tenantId && message.ChatId == chatId && ids.Contains(message.Id)
                && message.Kind == WhatsAppChatMessageKind.Form && message.Direction == WhatsAppMessageDirection.Outbound
                && message.Text != null && message.CreatedAtUtc > cutoffUtc && session.SentAtUtc > cutoffUtc && session.Inbox == inbox
                && session.SourceRef != null && (session.ProtectedPrefill != null || session.SourceAttachmentFieldId != null)
            select new WhatsAppSentDocumentPrefillRow(message.Id, session.ProtectedPrefill, session.SourceAttachmentFieldId != null))
            .ToArrayAsync(ct);
    }

    public Task<bool> HasDeliveredDocumentOfferAsync(Guid chatId, Guid documentId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return (from message in context.Set<WhatsAppChatMessage>().AsNoTracking()
                join session in context.Set<WhatsAppFlowSession>().AsNoTracking() on message.FlowSessionId equals (Guid?)session.Id
                where message.TenantId == tenantId && message.ChatId == chatId && message.Direction == WhatsAppMessageDirection.Outbound
                    && (message.Status == WhatsAppChatMessageStatus.Sent || message.Status == WhatsAppChatMessageStatus.Delivered
                        || message.Status == WhatsAppChatMessageStatus.Read)
                    && session.TenantId == tenantId && session.ConversationId == chatId && session.SourceRef == documentId
                select message.Id).AnyAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListHeldWithoutReplyAsync(IReadOnlyCollection<Guid> bindingIds, Guid closingMessageId, DateTime nowUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        if (bindingIds.Count == 0) return [];
        var ids = bindingIds.Distinct().ToArray();
        return await WhatsAppFlowSessionQueryFilters.OpenWithout(context, tenantContext.RequiredTenantId, nowUtc, closingMessageId).AsNoTracking()
            .Where(session => ids.Contains(session.BindingId)).Select(session => session.BindingId).Distinct().ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowOpenSessionsRow>> ListOpenSessionsAsync(IReadOnlyCollection<Guid> bindingIds, DateTime nowUtc,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(bindingIds);
        if (bindingIds.Count == 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        var ids = bindingIds.Distinct().ToArray();
        return await WhatsAppFlowSessionQueryFilters.Open(context, tenantId, nowUtc).AsNoTracking()
            .Where(session => ids.Contains(session.BindingId))
            .GroupBy(session => session.BindingId)
            .Select(group => new WhatsAppFlowOpenSessionsRow(group.Key, group.Max(session => session.ExpiresAtUtc), group.Count()))
            .ToListAsync(ct);
    }
}
