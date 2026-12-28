using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Legal;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Relee bajo el bloqueo de la cuenta, incluso cuando la preparación conserva el contexto de la preparación anterior.</summary>
internal sealed class DataExportRepository(ApplicationDbContext context) : IDataExportRepository
{
    public void Add(DataExport export)
    {
        context.RequireTransaction();
        context.DataExports.Add(export);
    }

    public void Remove(DataExport export)
    {
        context.RequireTransaction();
        context.DataExports.Remove(export);
    }

    public Task<DataExport?> GetAsync(Guid id, CancellationToken ct) =>
        context.DataExports.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);

    public async Task<DataExport?> GetForUpdateAsync(Guid id, CancellationToken ct)
    {
        context.RequireTransaction();
        var tracked = context.DataExports.Local.FirstOrDefault(item => item.Id == id);
        if (tracked is not null) await context.Entry(tracked).ReloadAsync(ct);
        return await context.DataExports.SingleOrDefaultAsync(item => item.Id == id, ct);
    }

    public Task<DataExport?> PendingAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.DataExports.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == userId
            && (item.State == DataExportState.Queued || item.State == DataExportState.Processing), ct);
    }

    public async Task<IReadOnlyList<Guid>> RevokeAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        var files = new List<Guid>();
        var active = context.DataExports.Where(item => item.UserId == userId && item.State != DataExportState.Revoked);
        await foreach (var item in active.OrderBy(item => item.Id).AsAsyncEnumerable().WithCancellation(ct))
        {
            item.Revoke();
            if (item.FileId.HasValue) files.Add(item.Id);
        }
        return files;
    }

    public async Task RemoveReleasedAsync(Guid userId, CancellationToken ct)
    {
        context.RequireTransaction();
        context.DataExports.RemoveRange(await context.DataExports
            .Where(item => item.UserId == userId && item.FileId == null).ToArrayAsync(ct));
    }

    public async Task<IReadOnlyList<DataExport>> ListPendingAsync(DateTime startedAtUtc, Guid? after, int limit, CancellationToken ct)
    {
        var due = context.DataExports.AsNoTracking().Where(item => item.RequestedAtUtc < startedAtUtc
            && (item.State == DataExportState.Queued || item.State == DataExportState.Processing || item.FileId != null));
        if (after.HasValue) due = due.Where(item => item.Id.CompareTo(after.Value) > 0);
        return await due.OrderBy(item => item.Id).Take(limit).ToArrayAsync(ct);
    }
}
