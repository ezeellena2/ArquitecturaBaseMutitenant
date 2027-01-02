using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Lee un lote con la función que cruza la cola, que exige estar adentro de la organización. Nunca trae nombres ni rutas.</summary>
internal sealed class FileBatchRepository(ApplicationDbContext context) : IFileBatchRepository
{
    public async Task<FileBatchRow> ReadAsync(Guid tenantId, Guid batchId, StuckWorkWindow window, CancellationToken ct)
    {
        var rows = await context.Database.SqlQuery<FileRow>($"""
            SELECT file_id AS "FileId", rescuable AS "Rescuable", in_use AS "InUse"
            FROM messaging.read_released_files({tenantId}, {window.ReleasedBeforeUtc}, {window.WindowStartUtc})
            WHERE batch_id = {batchId}
            """).ToListAsync(ct);
        // El rescate y la cola admiten hasta cien por pedido. Lo que quede se recupera con otra vista previa.
        return new([.. rows.Where(row => row.Rescuable).Select(row => row.FileId).Order().Take(StoredFileCleanupPolicy.BatchSize)],
            rows.Count(row => row.InUse), rows.Count(row => !row.Rescuable && !row.InUse));
    }

    public async Task<IReadOnlyList<Guid>> ClaimAsync(Guid tenantId, IReadOnlyCollection<Guid> fileIds, DateTime nowUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        if (fileIds.Count == 0) return [];
        var ids = fileIds.ToArray();
        // Como el rescate automático: el intento sumado es lo que le permite a la cola emitir otro pedido.
        return await context.Database.SqlQuery<Guid>($"""
            WITH due AS (
                SELECT "Id" FROM tenant."StoredFiles"
                WHERE "TenantId" = {tenantId} AND "Id" = ANY({ids}) AND "ReleasedAtUtc" IS NOT NULL
                  AND messaging.can_rescue_file("Id", "TenantId")
                ORDER BY "Id" FOR UPDATE SKIP LOCKED)
            UPDATE tenant."StoredFiles" AS file SET "CleanupAttempts" = file."CleanupAttempts" + 1,
                "CleanupDueAtUtc" = {nowUtc} + interval '20 hours'
            FROM due WHERE file."TenantId" = {tenantId} AND file."Id" = due."Id"
            RETURNING file."Id" AS "Value"
            """).ToArrayAsync(ct);
    }

    private sealed record FileRow(Guid FileId, bool Rescuable, bool InUse);
}
