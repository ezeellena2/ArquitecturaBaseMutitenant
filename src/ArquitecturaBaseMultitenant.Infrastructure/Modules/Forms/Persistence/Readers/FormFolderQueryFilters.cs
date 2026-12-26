using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// Filtros SQL compartidos por carpeta o sin carpeta para todos los listados de formularios y catálogos (E26, B5).
/// Filtrar por carpeta raíz incluye sus subcarpetas; un <c>folderId</c> ajeno o inexistente produce página vacía sin revelar existencia.
/// </summary>
internal static class FormFolderQueryFilters
{
    public static IQueryable<FormDefinition> FilterForms(
        ApplicationDbContext context, Guid tenantId, IQueryable<FormDefinition> forms, Guid? folderId, bool withoutFolder)
    {
        if (withoutFolder)
        {
            var links = context.Set<FormFolderForm>().AsNoTracking().Where(link => link.TenantId == tenantId);
            return forms.Where(form => !links.Any(link => link.FormId == form.Id));
        }

        if (folderId is { } targetId)
        {
            var links = context.Set<FormFolderForm>().AsNoTracking().Where(link => link.TenantId == tenantId);
            var subfolders = context.Set<FormFolder>().AsNoTracking()
                .Where(sub => sub.TenantId == tenantId && sub.ParentFolderId == targetId);
            return forms.Where(form => links.Any(link =>
                link.FormId == form.Id && (link.FolderId == targetId || subfolders.Any(sub => sub.Id == link.FolderId))));
        }

        return forms;
    }

    public static IQueryable<FormCatalog> FilterCatalogs(
        ApplicationDbContext context, Guid tenantId, IQueryable<FormCatalog> catalogs, Guid? folderId, bool withoutFolder)
    {
        if (withoutFolder)
        {
            var links = context.Set<FormFolderCatalog>().AsNoTracking().Where(link => link.TenantId == tenantId);
            return catalogs.Where(catalog => !links.Any(link => link.CatalogId == catalog.Id));
        }

        if (folderId is { } targetId)
        {
            var links = context.Set<FormFolderCatalog>().AsNoTracking().Where(link => link.TenantId == tenantId);
            var subfolders = context.Set<FormFolder>().AsNoTracking()
                .Where(sub => sub.TenantId == tenantId && sub.ParentFolderId == targetId);
            return catalogs.Where(catalog => links.Any(link =>
                link.CatalogId == catalog.Id && (link.FolderId == targetId || subfolders.Any(sub => sub.Id == link.FolderId))));
        }

        return catalogs;
    }
}
