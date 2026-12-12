using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormTemplateRepository(ApplicationDbContext database) : IFormTemplateRepository
{
    public Task<FormTemplate?> FindAsync(Guid templateId, CancellationToken ct) =>
        database.Set<FormTemplate>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == templateId, ct);

    public async Task<FormTemplate?> GetForUpdateAsync(Guid templateId, CancellationToken ct)
    {
        database.RequireTransaction();
        var rows = await database.Set<FormTemplate>().FromSqlInterpolated($"""
            SELECT *, xmin FROM platform."FormTemplates" WHERE "Id" = {templateId} FOR UPDATE
            """).ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public async Task<FormTemplate?> GetPublishedForShareAsync(Guid templateId, CancellationToken ct)
    {
        database.RequireTransaction();
        var rows = await database.Set<FormTemplate>().FromSqlInterpolated($"""
            SELECT *, xmin FROM platform."FormTemplates" WHERE "Id" = {templateId} AND "State" = 'Published' FOR SHARE
            """).AsNoTracking().ToListAsync(ct);
        return rows.SingleOrDefault();
    }

    public Task<FormTemplateVersion?> FindVersionAsync(Guid versionId, CancellationToken ct) =>
        database.Set<FormTemplateVersion>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == versionId, ct);

    public Task<FormTemplateCategory?> FindCategoryAsync(Guid categoryId, CancellationToken ct) =>
        database.Set<FormTemplateCategory>().SingleOrDefaultAsync(row => row.Id == categoryId, ct);

    public Task LockCategoriesAsync(CancellationToken ct) =>
        database.AcquireAdvisoryLocksAsync(["global:forms-template-categories"], ct);

    public Task<FormTemplateCategory?> FindAdjacentCategoryAsync(int position, FormCatalogMoveDirection direction, CancellationToken ct)
    {
        var categories = database.Set<FormTemplateCategory>();
        return direction == FormCatalogMoveDirection.Up
            ? categories.Where(row => row.Position < position).OrderByDescending(row => row.Position).FirstOrDefaultAsync(ct)
            : categories.Where(row => row.Position > position).OrderBy(row => row.Position).FirstOrDefaultAsync(ct);
    }

    public async Task<int> FindLastCategoryPositionAsync(CancellationToken ct) =>
        await database.Set<FormTemplateCategory>().MaxAsync(row => (int?)row.Position, ct) ?? 0;

    public Task<bool> CategoryHasTemplatesAsync(Guid categoryId, CancellationToken ct) =>
        database.Set<FormTemplate>().AnyAsync(row => row.CategoryId == categoryId || row.PublishedCategoryId == categoryId, ct);

    public void Add(FormTemplate template) { database.RequireTransaction(); database.Add(template); }
    public void Add(FormTemplateCategory category) { database.RequireTransaction(); database.Add(category); }
    public void Add(FormTemplateVersion version) { database.RequireTransaction(); database.Add(version); }
    public void MarkUpdated(FormTemplate template)
    {
        database.RequireTransaction();
        database.Entry(template).Property(value => value.Name).IsModified = true;
    }
    public void MarkUpdated(FormTemplateCategory category)
    {
        database.RequireTransaction();
        database.Entry(category).Property(value => value.Name).IsModified = true;
    }
    public void Remove(FormTemplateCategory category) { database.RequireTransaction(); database.Remove(category); }
}
