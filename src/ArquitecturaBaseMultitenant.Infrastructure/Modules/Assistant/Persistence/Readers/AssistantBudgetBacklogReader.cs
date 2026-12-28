using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Readers;

/// <summary>Cuenta los avisos del mes vigente que no llegaron a encolarse. El comienzo del mes no es la fecha del aviso.</summary>
internal sealed class AssistantBudgetBacklogReader(ApplicationDbContext context, IFeatureCatalog catalog) : IWorkBacklogReader
{
    public async Task<WorkBacklogRow> ReadAsync(StuckWorkWindow window, CancellationToken ct)
    {
        var active = context.Tenants.AsNoTracking().Where(tenant => tenant.Status == TenantStatus.Active)
            .WithModule(context, catalog.All.Single(module => module.Key == AssistantFeature.Key), window.NowUtc);
        var alerts = from alert in context.Set<AssistantBudgetAlert>().AsNoTracking()
                     join month in context.Set<AssistantBudgetMonth>().AsNoTracking() on alert.MonthId equals month.Id
                     where month.StartUtc <= window.NowUtc && month.EndUtc > window.NowUtc
                         && alert.EnqueuedAtUtc == null && alert.ExpiredAtUtc == null
                         && (alert.Scope == AssistantBudgetScope.Personal || active.Any(tenant => tenant.Id == alert.OrganizationId))
                     select alert.OrganizationId;
        var counts = await alerts.GroupBy(id => 1).Select(group => new
        {
            Items = group.LongCount(),
            Organizations = group.Where(id => id != Guid.Empty).Distinct().LongCount()
        }).SingleOrDefaultAsync(ct);
        var max = window.Limit + 1;
        return new("assistant.budget", (int)Math.Min(counts?.Items ?? 0, max),
            (int)Math.Min(counts?.Organizations ?? 0, max), null, null, 0);
    }
}
