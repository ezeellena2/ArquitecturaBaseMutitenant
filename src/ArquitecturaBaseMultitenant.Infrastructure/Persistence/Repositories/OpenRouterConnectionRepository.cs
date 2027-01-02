using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La primera alta comparte el bloqueo de rotación. Cada lectura de uso relee el singleton de Plataforma.</summary>
internal sealed class OpenRouterConnectionRepository(ApplicationDbContext db) : IOpenRouterConnectionRepository
{
    private Guid? transaction;
    private PlatformOpenRouterCredential? locked;

    public async Task<(uint Version, PlatformOpenRouterConnection? Connection)> ReadAsync(CancellationToken ct) =>
        Snapshot(await db.Set<PlatformOpenRouterCredential>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == PlatformOpenRouterConnection.SingletonId, ct));

    public async Task<(uint Version, PlatformOpenRouterConnection? Connection)> LockAsync(CancellationToken ct)
    {
        transaction = null;
        db.RequireTransaction();
        await db.AcquireAdvisoryLocksAsync(["global:openrouter-connection"], ct);
        var rows = db.Set<PlatformOpenRouterCredential>();
        var previous = rows.Local.SingleOrDefault();
        if (previous is not null)
        {
            var entry = db.Entry(previous);
            if (entry.State != EntityState.Unchanged) throw new InvalidOperationException("Connection already modified.");
            await entry.ReloadAsync(ct);
        }

        locked = await rows.SingleOrDefaultAsync(row => row.Id == PlatformOpenRouterConnection.SingletonId, ct);
        transaction = db.Database.CurrentTransaction!.TransactionId;
        return Snapshot(locked);
    }

    public void Set(PlatformOpenRouterConnection connection)
    {
        db.RequireTransaction();
        if (transaction != db.Database.CurrentTransaction!.TransactionId)
            throw new InvalidOperationException("Lock the platform connection before writing.");

        transaction = null;
        if (locked is null)
            db.Add(PlatformOpenRouterCredential.Create(connection));
        else
        {
            locked.Apply(connection);
            // Dos comprobaciones pueden tener la misma hora y resultado. Ambas deben invalidar la versión previa.
            db.Entry(locked).Property(row => row.LastTestedAtUtc).IsModified = true;
        }
    }

    private static (uint Version, PlatformOpenRouterConnection? Connection) Snapshot(PlatformOpenRouterCredential? row) =>
        (row?.Version ?? 0, row?.Snapshot());
}
