using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>Aplica D1 y D5 en SQL antes de contar, paginar o emitir un comprobante. Una fila ajena nunca abre un privado.</summary>
internal static class HelpdeskParticipationPolicy
{
    internal static IQueryable<Row> Current(ApplicationDbContext db, Guid tenantId, HelpdeskMemberAccess? member)
    {
        var enabled = member is { CanRequest: true } && member.TenantId == tenantId;
        var userId = member?.UserId;
        var periodId = member?.PeriodId;
        // Primero acotamos las participaciones por cuenta y período. La consulta correlacionada
        // busca a lo sumo un pedido por su clave completa y aplica la visibilidad dentro de esa búsqueda.
        return from row in db.Set<HelpdeskParticipant>().AsNoTracking()
               where enabled && row.TenantId == tenantId && row.UserId == userId && row.PeriodId == periodId
               from request in db.Set<HelpdeskRequest>().AsNoTracking()
                   .Where(item => item.TenantId == row.TenantId && item.Id == row.RequestId
                       && (item.AuthorId == row.UserId && item.AuthorPeriodId == row.PeriodId
                           || item.Visibility == HelpdeskVisibility.Shared && item.Status != HelpdeskRequestStatus.Deleted))
                   .OrderBy(item => item.Id).Take(1)
               select new Row { Request = request, RequestId = row.RequestId, SeenRevision = row.SeenRevision };
    }

    /// <summary>La consulta de «Míos» reutiliza el pedido del cruce y no necesita unir la misma tabla otra vez.</summary>
    internal sealed class Row
    {
        internal required HelpdeskRequest Request { get; init; }
        internal required Guid RequestId { get; init; }
        internal required long SeenRevision { get; init; }
    }
}
