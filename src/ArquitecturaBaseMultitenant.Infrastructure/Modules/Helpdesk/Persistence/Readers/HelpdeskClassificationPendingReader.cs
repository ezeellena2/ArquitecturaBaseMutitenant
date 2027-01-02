using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Reservas de clasificación con algo para cerrar: vencidas sin uso o con una referencia que ya se puede consultar.</summary>
internal sealed class HelpdeskClassificationPendingReader(ApplicationDbContext db, ITenantContext tenant, TimeProvider clock)
{
    // Un mes calendario y unos días más: después, el período ya no admite pedidos y la reserva no le resta lugar a nadie.
    private const int WindowDays = 35;

    /// <summary>De lo más nuevo a lo más viejo, sobre el índice por día: una referencia que ya no se puede leer no demora a las demás.</summary>
    internal async Task<(HelpdeskTicketTarget[] Items, (DateOnly Day, Guid Id)? Next)> PageAsync((DateOnly Day, Guid Id)? after,
        int limit, CancellationToken ct)
    {
        if (tenant.TenantId.HasValue) return ([], null);
        var now = clock.GetUtcNow().UtcDateTime;
        var from = DateOnly.FromDateTime(now).AddDays(-WindowDays);
        var day = after?.Day ?? DateOnly.MaxValue;
        var id = after?.Id ?? Guid.Empty;
        var rows = await db.Set<PlatformClassificationOperation>().AsNoTracking()
            .Where(row => row.DayUtc >= from && (row.DayUtc < day || row.DayUtc == day && row.OperationId.CompareTo(id) < 0))
            .Where(row => !row.Released && row.Reference == null)
            .Where(row => !row.Claimed && row.ExpiresAtUtc <= now || row.Claimed && db.Set<PlatformClassificationOffer>()
                .Any(offer => offer.OperationId == row.OperationId && offer.GenerationId != null))
            .OrderByDescending(row => row.DayUtc).ThenByDescending(row => row.OperationId).Take(limit)
            .Select(row => new { row.DayUtc, row.OperationId, row.OrganizationId }).ToListAsync(ct);
        return ([.. rows.Select(row => new HelpdeskTicketTarget(row.OrganizationId, row.OperationId))],
            rows.Count < limit ? null : (rows[^1].DayUtc, rows[^1].OperationId));
    }
}
