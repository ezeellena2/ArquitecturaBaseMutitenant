using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Cuenta en la bandeja central las entregas frenadas. Ya no tienen turno, así que la cola no las muestra.</summary>
internal sealed class HelpdeskDeliveryBacklogReader(ApplicationDbContext context) : IWorkBacklogReader
{
    private const string Key = "helpdesk.requests";

    public async Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
    {
        // La bandeja no guarda cuándo se frenó: cuenta desde lo último que se supo de Jira o desde el alta.
        var counts = await context.Set<HelpdeskTicket>().AsNoTracking()
            .Where(row => row.DeliveryState == HelpdeskDeliveryState.Stopped && row.Status != HelpdeskRequestStatus.Deleted)
            .Select(row => new { row.OrganizationId, SinceUtc = row.JiraUpdatedAtUtc ?? row.CreatedAtUtc })
            .GroupBy(row => 1).Select(group => new
            {
                Items = group.LongCount(row => row.SinceUtc >= window.WindowStartUtc),
                Older = group.LongCount(row => row.SinceUtc < window.WindowStartUtc),
                SinceUtc = group.Where(row => row.SinceUtc >= window.WindowStartUtc).Min(row => (DateTime?)row.SinceUtc),
                Organizations = group.Where(row => row.SinceUtc >= window.WindowStartUtc).Select(row => row.OrganizationId)
                    .Distinct().LongCount(),
            }).SingleOrDefaultAsync(ct);
        var max = window.Limit + 1;
        return counts is null ? new(Key, 0, 0, null, null, 0)
            : new(Key, (int)Math.Min(counts.Items, max), (int)Math.Min(counts.Organizations, max), null,
                counts.SinceUtc, (int)Math.Min(counts.Older, max));
    }
}
