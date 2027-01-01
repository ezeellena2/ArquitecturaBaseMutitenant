using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Readers;

/// <summary>La lectura del pedido solo abre la proyección privada. Las dos lecturas de Plataforma usan tablas centrales.</summary>
internal sealed class HelpdeskFailureReader(ApplicationDbContext context, ITenantContext tenant) : IHelpdeskFailureReader
{
    public Task<HelpdeskFailureRequestRow?> FindSummaryAsync(Guid organizationId, Guid requestId, CancellationToken ct)
    {
        if (organizationId == Guid.Empty || tenant.TenantId != organizationId || tenant.TenantKind != TenantKind.Business)
            return Task.FromResult<HelpdeskFailureRequestRow?>(null);
        return context.Set<HelpdeskIncidentSummary>().AsNoTracking()
            .Where(row => row.TenantId == organizationId && row.Id == requestId)
            .Select(row => new HelpdeskFailureRequestRow(row.Id,
                new HelpdeskFailureSummaryRow(row.TenantId, row.Reference, row.OccurredAtUtc, row.Status)))
            .SingleOrDefaultAsync(ct);
    }

    public async Task<PlatformHelpdeskIncidentsResponse> ListAsync(PlatformHelpdeskIncidentsQuery query, CancellationToken ct)
    {
        var organizations = context.Set<Tenant>().AsNoTracking();
        var page = await context.Set<HelpdeskIncident>().AsNoTracking()
            .Select(row => new
            {
                row.Id,
                row.OrganizationId,
                OrganizationName = organizations.Where(org => org.Id == row.OrganizationId).Select(org => org.Name).FirstOrDefault(),
                row.Reference,
                row.OccurredAtUtc,
                row.Status,
                row.Occurrences,
            })
            .ToCursorResultAsync(query, row => row.OccurredAtUtc, row => row.Id, ct);
        var items = page.Items.Select(row => new PlatformHelpdeskIncidentResponse(row.Id, row.OrganizationId,
            row.OrganizationName, row.Reference, row.OccurredAtUtc, row.Status, row.Occurrences)).ToArray();
        return new(items, page.NextCursor, page.HasMore);
    }

    public Task<HelpdeskFailureRow?> FindIncidentAsync(Guid id, CancellationToken ct)
    {
        var organizations = context.Set<Tenant>().AsNoTracking();
        return context.Set<HelpdeskIncident>().AsNoTracking().Where(row => row.Id == id)
            .Select(row => new HelpdeskFailureRow(
                new PlatformHelpdeskIncidentResponse(row.Id, row.OrganizationId,
                    organizations.Where(org => org.Id == row.OrganizationId).Select(org => org.Name).FirstOrDefault(),
                    row.Reference, row.OccurredAtUtc, row.Status, row.Occurrences),
                new HelpdeskFailureDiagnosis(row.Category, row.EventId, row.ExceptionType)))
            .SingleOrDefaultAsync(ct);
    }
}
