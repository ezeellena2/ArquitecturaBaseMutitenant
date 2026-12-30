using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La fila ausente equivale a versión cero. Nunca se lee la clave desde una caché de configuración.</summary>
internal sealed class JiraConnectionRepository(ApplicationDbContext db) : IJiraConnectionRepository
{
    public Task<PlatformJiraConnection?> FindAsync(CancellationToken ct) =>
        db.Set<PlatformJiraConnection>().AsNoTracking().SingleOrDefaultAsync(item => item.Id == PlatformJiraConnection.SingletonId, ct);

    public Task<string?> FindSiteAsync(CancellationToken ct) =>
        db.Set<PlatformJiraConnection>().AsNoTracking().Where(row => row.Id == PlatformJiraConnection.SingletonId)
            .Select(row => row.Site).SingleOrDefaultAsync(ct);

    public async Task<PlatformJiraConnection?> GetForUpdateAsync(uint expectedVersion, CancellationToken ct)
    {
        db.RequireTransaction();
        await db.AcquireAdvisoryLocksAsync(["global:jira-connection"], ct);
        var existing = await db.Set<PlatformJiraConnection>().SingleOrDefaultAsync(item => item.Id == PlatformJiraConnection.SingletonId, ct);
        if ((existing?.Version ?? 0) != expectedVersion) throw new ConcurrencyConflictException();
        return existing;
    }

    public void Add(PlatformJiraConnection row)
    {
        db.RequireTransaction();
        db.Set<PlatformJiraConnection>().Add(row);
    }
}
