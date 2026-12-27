using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Platform;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;

/// <summary>Lectura acotada por trabajo para los horarios y página por fecha y número para el historial.</summary>
public interface IScheduledJobRunReader
{
    Task<IReadOnlyList<ScheduledJobRunRow>> LatestAsync(string[] ids, CancellationToken ct);
    Task<IReadOnlyList<ScheduledJobCounts>> TotalsAsync(string[] ids, DateTime sinceUtc, CancellationToken ct);
    Task<CursorResult<ScheduledJobRunRow>> ListAsync(string[] ids, ListScheduledJobRunsRequest request,
        JobAttentionFilter filter, CancellationToken ct);
}
