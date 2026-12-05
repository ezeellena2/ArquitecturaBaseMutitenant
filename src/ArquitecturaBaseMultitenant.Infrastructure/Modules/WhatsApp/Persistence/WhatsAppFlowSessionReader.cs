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
                session.SentAtUtc))
            .SingleOrDefaultAsync(ct);
    }
}
