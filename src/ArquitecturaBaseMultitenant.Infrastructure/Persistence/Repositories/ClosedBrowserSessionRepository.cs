using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Los cierres de sesión del navegador (KAN-739), por el hash del identificador de la cookie.</summary>
internal sealed class ClosedBrowserSessionRepository(ApplicationDbContext context) : IClosedBrowserSessionRepository
{
    public Task LockAsync(string sessionIdHash, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionIdHash);
        return context.AcquireAdvisoryLocksAsync(["browser-session:" + sessionIdHash], cancellationToken);
    }

    // Sin transacción propia: la validación de la cookie la consulta en cada pedido (ClosedBrowserSessionCookieGuard).
    public Task<bool> IsClosedAsync(string sessionIdHash, CancellationToken cancellationToken)
    {
        return context.ClosedBrowserSessions.AsNoTracking()
            .AnyAsync(session => session.SessionIdHash == sessionIdHash, cancellationToken);
    }

    public void Add(ClosedBrowserSession session)
    {
        context.RequireTransaction();
        context.ClosedBrowserSessions.Add(session);
    }

    public Task<int> DeleteExpiredAsync(DateTime nowUtc, int batchSize, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        return context.Database.ExecuteSqlAsync($"""
            DELETE FROM identity."ClosedBrowserSessions" WHERE "Id" IN (
                SELECT "Id" FROM identity."ClosedBrowserSessions" WHERE "KeepUntilUtc" <= {nowUtc}
                ORDER BY "KeepUntilUtc" LIMIT {batchSize} FOR UPDATE SKIP LOCKED)
            """, cancellationToken);
    }
}
