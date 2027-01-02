using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Los lotes de archivos liberados que siguen guardados. Cuál archivo falló no se sabe: el lote falla entero.</summary>
internal sealed class FileBatchCaseReader(ApplicationDbContext context) : IStuckWorkCaseReader
{
    public string FunctionKey => "files";

    public async Task<IReadOnlyList<WorkCaseRow>> ListAsync(Guid tenantId, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        CancellationToken ct) =>
        [.. (await BatchesAsync(tenantId, null, window, ct)).Select(Case)];

    public async Task<WorkCaseEvidenceRow?> FindAsync(Guid tenantId, Guid id, StuckWorkWindow window, IReadOnlyCollection<Guid> reconciled,
        int skipParts, int takeParts, CancellationToken ct)
    {
        if ((await BatchesAsync(tenantId, id, window, ct)).SingleOrDefault() is not { } batch) return null;
        var history = new List<WorkCaseStepRow> { new(batch.SinceUtc, "Released") };
        if (batch.RequestedAtUtc is { } requested) history.Add(new(requested, "Requested"));
        if (batch.LastAttemptAtUtc is { } attempt) history.Add(new(attempt, "Attempt"));
        return new(Case(batch), new WorkCaseSummaryResponse
        {
            Deleted = Math.Max(0, batch.Total - batch.Remaining),
            Pending = batch.Pending,
            LastAttemptAtUtc = batch.LastAttemptAtUtc,
        }, history);
    }

    // Lo que se borra se puede repetir sin daño: un intento abandonado o sin respuesta es una falla y no un resultado dudoso.
    private WorkCaseRow Case(BatchRow batch) => new(batch.Id, FunctionKey, batch.Status switch
    {
        "failed" or "review" => WorkState.Failed,
        "ready" when batch.LastAttemptAtUtc is not null => WorkState.Retrying,
        _ => WorkState.Late,
    }, batch.SinceUtc);

    private async Task<IReadOnlyList<BatchRow>> BatchesAsync(Guid tenantId, Guid? id, StuckWorkWindow window, CancellationToken ct) =>
        await context.Database.SqlQuery<BatchRow>($"""
            SELECT batch_id AS "Id", min(released_at) AS "SinceUtc", min(requested_at) AS "RequestedAtUtc",
                   max(attempted_at) AS "LastAttemptAtUtc", min(status) AS "Status", max(total)::integer AS "Total",
                   count(*)::integer AS "Remaining", (count(*) FILTER (WHERE NOT in_use))::integer AS "Pending"
            FROM messaging.read_released_files({tenantId}, {window.ReleasedBeforeUtc}, {window.WindowStartUtc})
            WHERE {id}::uuid IS NULL OR batch_id = {id}
            GROUP BY batch_id HAVING count(*) FILTER (WHERE NOT in_use) > 0
            ORDER BY min(released_at) DESC, batch_id DESC LIMIT {window.Limit}
            """).ToListAsync(ct);

    private sealed record BatchRow(Guid Id, DateTime SinceUtc, DateTime? RequestedAtUtc, DateTime? LastAttemptAtUtc, string? Status,
        int Total, int Remaining, int Pending);
}
