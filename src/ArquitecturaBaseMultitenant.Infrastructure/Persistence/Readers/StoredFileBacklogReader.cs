using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Cuenta los archivos liberados que siguen guardados sin consultar las rutas ni abrir organizaciones.</summary>
internal sealed class StoredFileBacklogReader(ApplicationDbContext context) : IWorkBacklogReader
{
    public Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct) =>
        context.Database.SqlQuery<WorkBacklogRow>($"""
            SELECT 'files' AS "Key", items AS "Items", organizations AS "Organizations",
                   people AS "People", since_utc AS "SinceUtc", older AS "Older"
            FROM tenant.read_stuck_files({window.ReleasedBeforeUtc}, {window.WindowStartUtc}, {window.Limit})
            """).SingleAsync(ct);
}
