using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormCatalogProposalReader(ApplicationDbContext context, ITenantContext tenant) : IFormCatalogProposalReader
{
    private static readonly Expression<Func<FormCatalog, FormCatalogProposalRow>> ToTarget =
        catalog => new FormCatalogProposalRow(catalog.Id, catalog.Name, catalog.Version);

    public Task<FormCatalogProposalRow?> FindAsync(Guid id, CancellationToken ct) =>
        Pending().Where(catalog => catalog.Id == id).Select(ToTarget).SingleOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormCatalogProposalRow>> MatchAsync(string name, CancellationToken ct)
    {
        var pending = Pending();
        var exact = await Candidates(pending.ApplyExactSearch(name, catalog => catalog.Name), ct);
        return exact.Count > 0 ? exact : await Candidates(pending.ApplySearch(name, catalog => catalog.Name), ct);
    }

    private IQueryable<FormCatalog> Pending()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormCatalog>().AsNoTracking().Where(catalog => catalog.TenantId == tenantId
            && catalog.ProposalState == FormCatalogProposalState.Pending && !catalog.IsActive);
    }

    private static Task<List<FormCatalogProposalRow>> Candidates(IQueryable<FormCatalog> catalogs, CancellationToken ct) =>
        catalogs.OrderBy(catalog => catalog.Id).Take(2).Select(ToTarget).ToListAsync(ct);
}
