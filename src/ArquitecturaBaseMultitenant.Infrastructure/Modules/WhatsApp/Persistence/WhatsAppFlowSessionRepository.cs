using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowSessionRepository(ApplicationDbContext context, ITenantContext tenantContext) : IWhatsAppFlowSessionRepository
{
    public void Add(WhatsAppFlowSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        context.Set<WhatsAppFlowSession>().Add(session);
    }

    public async Task<WhatsAppFlowSession?> GetByTokenHashForUpdateAsync(string tokenHash, CancellationToken ct)
    {
        context.RequireTransaction();
        if (string.IsNullOrWhiteSpace(tokenHash)) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "TokenHash" = {tokenHash}
            FOR UPDATE
            """).ToArrayAsync(ct);
        var session = rows.SingleOrDefault();
        if (session is not null && context.Entry(session).State == EntityState.Unchanged)
        {
            await context.Entry(session).ReloadAsync(ct);
        }

        return session;
    }

    public async Task<WhatsAppFlowSession?> GetForUpdateAsync(Guid sessionId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (sessionId == Guid.Empty) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "Id" = {sessionId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        var session = rows.SingleOrDefault();
        if (session is not null && context.Entry(session).State == EntityState.Unchanged)
        {
            await context.Entry(session).ReloadAsync(ct);
        }

        return session;
    }

    public async Task<WhatsAppFlowSession?> GetByResponseMessageForUpdateAsync(Guid responseMessageId, CancellationToken ct)
    {
        context.RequireTransaction();
        if (responseMessageId == Guid.Empty) return null;
        var tenantId = tenantContext.RequiredTenantId;
        var rows = await context.Set<WhatsAppFlowSession>().FromSqlInterpolated($"""
            SELECT * FROM tenant."WhatsAppFlowSessions"
            WHERE "TenantId" = {tenantId} AND "ResponseMessageId" = {responseMessageId}
            FOR UPDATE
            """).ToArrayAsync(ct);
        var session = rows.SingleOrDefault();
        if (session is not null && context.Entry(session).State == EntityState.Unchanged)
        {
            await context.Entry(session).ReloadAsync(ct);
        }

        return session;
    }
}
