using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormAuthoringReader(ApplicationDbContext context, ITenantContext tenant) : IFormAuthoringReader
{
    public Task<PagedResult<FormAuthoringFormRow>> ListFormsAsync(PagedRequest page, CancellationToken ct) =>
        Forms().ApplySearch(page.Search, row => row.Name).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new FormAuthoringFormRow(row.Id, row.Name, row.Prefix, row.Audience, row.Draft))
            .ToPagedResultAsync(page, ct);

    public Task<PagedResult<FormAuthoringCatalogRow>> ListCatalogsAsync(PagedRequest page, CancellationToken ct) =>
        Catalogs().Where(row => row.IsActive).ApplySearch(page.Search, row => row.Name).OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new FormAuthoringCatalogRow(row.Id, row.Name, row.Source, row.ValueType, row.FieldsJson))
            .ToPagedResultAsync(page, ct);

    public async Task<IReadOnlyList<Guid>> ListExistingCatalogIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : await Catalogs().Where(row => ids.Contains(row.Id)).Select(row => row.Id).ToArrayAsync(ct);

    public Task<bool> ExistsAsync(FormAuthoringKind kind, Guid id, CancellationToken ct) => kind == FormAuthoringKind.Form
        ? Forms().AnyAsync(row => row.Id == id, ct)
        : Catalogs().AnyAsync(row => row.Id == id, ct);

    private IQueryable<FormDefinition> Forms() => context.Set<FormDefinition>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId && !row.IsDeleted);

    private IQueryable<FormCatalog> Catalogs() => context.Set<FormCatalog>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId);
}
