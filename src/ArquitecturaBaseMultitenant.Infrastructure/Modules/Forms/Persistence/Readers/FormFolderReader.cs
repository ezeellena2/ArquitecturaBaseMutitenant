using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>Proyecciones de solo lectura para menú, panel, selectores y badges de carpetas (E26).</summary>
internal sealed class FormFolderReader(ApplicationDbContext context, ITenantContext tenantContext) : IFormFolderReader
{
    public Task<bool> ExistsAsync(Guid folderId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolder>().AsNoTracking()
            .AnyAsync(folder => folder.TenantId == tenantId && folder.Id == folderId, ct);
    }

    public async Task<IReadOnlyList<FormFolderMetaRow>> ListAllMetaAsync(CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<FormFolder>().AsNoTracking()
            .Where(folder => folder.TenantId == tenantId)
            .OrderBy(folder => folder.Name).ThenBy(folder => folder.Id)
            .Select(folder => new FormFolderMetaRow(
                folder.Id, folder.ParentFolderId, folder.Name, folder.Icon ?? FormIcon.Folder, folder.SystemKey, folder.Version))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListFolderIdsWithVisibleFormsAsync(FormFolderMenuVisibility visibility, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(visibility);
        return await MenuForms(visibility).Select(form => form.FolderId).Distinct().ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ListVisibleFormCountsAsync(
        FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(visibility);
        ArgumentNullException.ThrowIfNull(folderIds);
        Guid[] ids = [.. folderIds.Distinct()];
        if (ids.Length == 0) return new Dictionary<Guid, int>();
        return await MenuForms(visibility).Where(form => ids.Contains(form.FolderId))
            .GroupBy(form => form.FolderId)
            .Select(group => new { FolderId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.FolderId, row => row.Count, ct);
    }

    public async Task<IReadOnlyList<FormFolderMenuFormRow>> ListVisibleMenuFormsAsync(
        FormFolderMenuVisibility visibility, IReadOnlyCollection<Guid> folderIds, int perFolder, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(visibility);
        ArgumentNullException.ThrowIfNull(folderIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(perFolder);
        Guid[] ids = [.. folderIds.Distinct()];
        if (ids.Length == 0) return [];
        var visible = MenuForms(visibility).Where(form => ids.Contains(form.FolderId));
        return await (from folder in AllFolders().Where(row => ids.Contains(row.Id))
                      from form in visible.Where(row => row.FolderId == folder.Id)
                          .OrderBy(row => row.Name).ThenBy(row => row.FormId).Take(perFolder)
                      orderby form.Name, form.FormId
                      select new FormFolderMenuFormRow(form.FolderId, form.FormId, form.Name, form.Audience, form.HasPendingApproval))
            .ToListAsync(ct);
    }

    public Task<PagedResult<FormFolderPlacedFormRow>> SearchVisibleMenuFormsAsync(
        SearchFormFolderMenuFormsRequest request, FormFolderMenuVisibility visibility, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(visibility);
        var folders = FoldersInTree();
        if (request.FolderId is { } folderId)
            folders = folders.Where(folder => folder.Id == folderId || folder.ParentFolderId == folderId);
        var visible = MenuForms(visibility).ApplySearch(request.Search, form => form.Name);
        return (from form in visible
                join folder in folders on form.FolderId equals folder.Id
                orderby form.Name, form.FormId, folder.RootName, folder.Level, folder.Name, folder.Id
                select new FormFolderPlacedFormRow(form.FormId, form.Name, form.Audience, form.HasPendingApproval,
                    folder.Id, folder.Name, folder.ParentFolderId, folder.ParentName))
            .ToPagedResultAsync(request, ct);
    }

    public Task<int> CountCatalogsInFoldersAsync(IReadOnlyCollection<Guid> folderIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(folderIds);
        Guid[] ids = [.. folderIds.Distinct()];
        if (ids.Length == 0) return Task.FromResult(0);
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolderCatalog>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && ids.Contains(link.FolderId))
            .Select(link => link.CatalogId).Distinct().CountAsync(ct);
    }

    public async Task<FormFolderCountsRow?> FindDetailCountsAsync(Guid folderId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        if (!await ExistsAsync(folderId, ct)) return null;

        var subfolderIds = await context.Set<FormFolder>().AsNoTracking()
            .Where(folder => folder.TenantId == tenantId && folder.ParentFolderId == folderId)
            .Select(folder => folder.Id)
            .ToArrayAsync(ct);
        Guid[] treeIds = [folderId, .. subfolderIds];

        // Join con FormDefinitions excluye formularios con borrado lógico (filtro global SoftDelete).
        var activeFormLinks = from link in context.Set<FormFolderForm>().AsNoTracking()
                              where link.TenantId == tenantId && treeIds.Contains(link.FolderId)
                              join form in context.Set<FormDefinition>().AsNoTracking().Where(f => f.TenantId == tenantId)
                                  on link.FormId equals form.Id
                              select new { link.FolderId, link.FormId };

        var directFormCount = await activeFormLinks.Where(link => link.FolderId == folderId)
            .Select(link => link.FormId).Distinct().CountAsync(ct);
        var totalFormCount = subfolderIds.Length == 0
            ? directFormCount
            : await activeFormLinks.Select(link => link.FormId).Distinct().CountAsync(ct);

        var catalogLinks = context.Set<FormFolderCatalog>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && treeIds.Contains(link.FolderId));
        var directCatalogCount = await catalogLinks.Where(link => link.FolderId == folderId)
            .Select(link => link.CatalogId).Distinct().CountAsync(ct);
        var totalCatalogCount = subfolderIds.Length == 0
            ? directCatalogCount
            : await catalogLinks.Select(link => link.CatalogId).Distinct().CountAsync(ct);

        return new FormFolderCountsRow(subfolderIds.Length, totalFormCount, totalCatalogCount, directFormCount, directCatalogCount);
    }

    public Task<PagedResult<FormFolderOptionRow>> ListOptionsAsync(
        ListFormFolderOptionsRequest request, FormFolderOptionVisibility visibility, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(visibility);
        var folders = ApplyOptionVisibility(FoldersInTree(), visibility);
        if (request.RootsOnly) folders = folders.Where(folder => folder.ParentFolderId == null);
        if (request.ExcludeFolderId is { } excluded) folders = folders.Where(folder => folder.Id != excluded);
        // Las ya elegidas que no entran en la página del selector: una borrada, ajena o que no ve no viene, sin decir por qué.
        if (request.Ids is { Count: > 0 })
        {
            Guid[] ids = [.. request.Ids.Distinct()];
            folders = folders.Where(folder => ids.Contains(folder.Id));
        }

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // Una subcarpeta se lee «Raíz / Subcarpeta»: también se encuentra por su raíz. Cada parte usa el índice del nombre.
            var named = AllFolders().ApplySearch(request.Search, folder => folder.Name).Select(folder => folder.Id);
            folders = folders.Where(folder => named.Contains(folder.Id)
                || (folder.ParentFolderId != null && named.Contains(folder.ParentFolderId.Value)));
        }

        return folders.OrderBy(folder => folder.RootName).ThenBy(folder => folder.Level)
            .ThenBy(folder => folder.Name).ThenBy(folder => folder.Id)
            .Select(folder => new FormFolderOptionRow(
                folder.Id, folder.ParentFolderId, folder.ParentName, folder.Name, folder.Icon, folder.SystemKey))
            .ToPagedResultAsync(request, ct);
    }

    public Task<PagedResult<FormFolderFormOptionRow>> ListAssignableFormsAsync(ListFormFolderFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        var tenantId = tenantContext.RequiredTenantId;
        var assignedLinks = context.Set<FormFolderForm>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.FolderId == request.FolderId);

        var rows = from form in context.Set<FormDefinition>().AsNoTracking().Where(f => f.TenantId == tenantId)
                   join state in context.Set<FormDefinitionState>().AsNoTracking().Where(s => s.TenantId == tenantId)
                       on form.Id equals state.DefinitionId into stateGroup
                   from state in stateGroup.DefaultIfEmpty()
                   join link in assignedLinks
                       on form.Id equals link.FormId into linkGroup
                   from link in linkGroup.DefaultIfEmpty()
                   where state == null || state.DeactivatedAtUtc == null
                   select new AssignableFormProjection
                   {
                       Id = form.Id,
                       Name = form.Name,
                       IsPublished = state != null && state.ActiveVersionId != null,
                       Assigned = link != null,
                   };

        return rows.ApplySearch(request.Search, row => row.Name)
            .OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new FormFolderFormOptionRow(
                row.Id,
                row.Name,
                row.IsPublished ? FormStatus.Published : FormStatus.Draft,
                row.Assigned))
            .ToPagedResultAsync(request, ct);
    }

    public Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListFormBadgesAsync(
        IReadOnlyCollection<Guid> formIds, int perElement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        Guid[] ids = [.. formIds.Distinct()];
        var tenantId = tenantContext.RequiredTenantId;
        var forms = context.Set<FormDefinition>().AsNoTracking()
            .Where(form => form.TenantId == tenantId && ids.Contains(form.Id)).Select(form => form.Id);
        return ListBadgesAsync(ids, forms, FormLinks(), perElement, ct);
    }

    public Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListCatalogBadgesAsync(
        IReadOnlyCollection<Guid> catalogIds, int perElement, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        Guid[] ids = [.. catalogIds.Distinct()];
        var tenantId = tenantContext.RequiredTenantId;
        var catalogs = context.Set<FormCatalog>().AsNoTracking()
            .Where(catalog => catalog.TenantId == tenantId && ids.Contains(catalog.Id)).Select(catalog => catalog.Id);
        return ListBadgesAsync(ids, catalogs, CatalogLinks(), perElement, ct);
    }

    public Task<IReadOnlyDictionary<Guid, uint>> ListFormFolderVersionsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct) =>
        ListVersionsAsync(formIds, FormLinks(), ct);

    public Task<IReadOnlyDictionary<Guid, uint>> ListCatalogFolderVersionsAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct) =>
        ListVersionsAsync(catalogIds, CatalogLinks(), ct);

    public async Task<IReadOnlyList<Guid>?> ListFolderIdsForFormAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var exists = await context.Set<FormDefinition>().AsNoTracking()
            .AnyAsync(form => form.TenantId == tenantId && form.Id == formId, ct);
        if (!exists) return null;

        return await context.Set<FormFolderForm>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.FormId == formId)
            .OrderBy(link => link.FolderId)
            .Select(link => link.FolderId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>?> ListFolderIdsForCatalogAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var exists = await context.Set<FormCatalog>().AsNoTracking()
            .AnyAsync(catalog => catalog.TenantId == tenantId && catalog.Id == catalogId, ct);
        if (!exists) return null;

        return await context.Set<FormFolderCatalog>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.CatalogId == catalogId)
            .OrderBy(link => link.FolderId)
            .Select(link => link.FolderId)
            .ToListAsync(ct);
    }

    public Task<FormFolderMetaRow?> FindBySystemKeyAsync(string systemKey, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolder>().AsNoTracking()
            .Where(folder => folder.TenantId == tenantId && folder.SystemKey == systemKey)
            .Select(folder => new FormFolderMetaRow(
                folder.Id, folder.ParentFolderId, folder.Name, folder.Icon ?? FormIcon.Folder, folder.SystemKey, folder.Version))
            .SingleOrDefaultAsync(ct);
    }

    /// <summary>
    /// Lo que la persona ve al navegar por las carpetas (CM5): cada formulario activo que puede abrir, una vez por carpeta. Es la única
    /// regla de visibilidad del menú, los conteos, el panel y la búsqueda.
    /// </summary>
    private IQueryable<MenuFormProjection> MenuForms(FormFolderMenuVisibility visibility)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var pending = PendingFormIds(visibility);
        var forms = from link in context.Set<FormFolderForm>().AsNoTracking()
                    where link.TenantId == tenantId
                    join available in FormAvailabilityQueryFilters.Available(context, tenantId) on link.FormId equals available.Form.Id
                    select new MenuFormProjection
                    {
                        FolderId = link.FolderId,
                        FormId = available.Form.Id,
                        Name = available.Version.Name,
                        Audience = available.Version.Audience,
                        HasPendingApproval = pending.Contains(available.Form.Id),
                    };
        if (visibility.CanReadRecords || visibility.CanReadForms || visibility.CanManageFolders) return forms;

        var canCreate = visibility.CanCreateRecords;
        return forms.Where(form => form.HasPendingApproval
            || (canCreate && (form.Audience == FormAudience.Employees || form.Audience == FormAudience.Both)));
    }

    /// <summary>
    /// Los formularios que la persona ve en sus listados, con el filtro de cada uno: así «Carpeta» ofrece toda carpeta que nombra una
    /// fila. Son más que los del menú, que muestra solo lo que se puede abrir.
    /// </summary>
    private IQueryable<Guid> ListedFormIds(FormFolderMenuVisibility visibility)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var forms = context.Set<FormDefinition>().AsNoTracking().Where(form => form.TenantId == tenantId).Select(form => form.Id);
        if (visibility.CanReadForms || visibility.CanManageFolders) return forms;
        if (visibility.CanReadRecords) return FormAvailabilityQueryFilters.Published(context, tenantId).Select(row => row.Form.Id);

        // «Pendientes» no mira la baja. «Cargar» no mira la audiencia y conserva los dados de baja con respuestas propias.
        var pending = PendingFormIds(visibility);
        var listed = forms.Where(id => pending.Contains(id));
        if (!visibility.CanCreateRecords) return listed;

        listed = listed.Concat(FormAvailabilityQueryFilters.Available(context, tenantId).Select(row => row.Form.Id));
        return visibility.MemberUserId is { } memberId
            ? listed.Concat(FormAvailabilityQueryFilters.DeactivatedWithOwnRecords(context, tenantId, memberId).Select(row => row.Form.Id))
            : listed;
    }

    private IQueryable<Guid> PendingFormIds(FormFolderMenuVisibility visibility) =>
        (visibility.ApprovalViewer is { } viewer
            ? FormApprovalQueryFilters.Pending(context, tenantContext.RequiredTenantId, viewer)
            : context.Set<FormApprovalTask>().AsNoTracking().Where(_ => false))
        .Select(task => task.DefinitionId);

    // Una raíz se ofrece también por lo que tienen sus subcarpetas, porque filtrar por ella las incluye.
    private IQueryable<FolderProjection> ApplyOptionVisibility(
        IQueryable<FolderProjection> folders, FormFolderOptionVisibility visibility)
    {
        if (visibility.Mode == FormFolderOptionVisibilityMode.All) return folders;

        var filled = FilledFolderIds(visibility);
        var parents = AllFolders().Where(folder => folder.ParentFolderId != null && filled.Contains(folder.Id))
            .Select(folder => folder.ParentFolderId!.Value);
        return folders.Where(folder => filled.Contains(folder.Id) || parents.Contains(folder.Id));
    }

    private IQueryable<Guid> FilledFolderIds(FormFolderOptionVisibility visibility)
    {
        var withCatalogs = CatalogLinks().Select(link => link.FolderId);
        if (visibility.Mode == FormFolderOptionVisibilityMode.WithCatalogsOnly) return withCatalogs;

        var listed = ListedFormIds(visibility.FormVisibility!);
        var withForms = FormLinks().Where(link => listed.Contains(link.TargetId)).Select(link => link.FolderId);
        return visibility.IncludeCatalogFolders ? withForms.Concat(withCatalogs) : withForms;
    }

    /// <summary>
    /// Las primeras carpetas de cada elemento, en el orden del filtro «Carpeta», y cuántas tiene. El corte va en la base, porque uno puede
    /// estar en 500. El total cuenta los vínculos sin leer las carpetas: la clave foránea garantiza que existen.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, FormFolderBadgesRow>> ListBadgesAsync(
        Guid[] ids, IQueryable<Guid> targets, IQueryable<FolderLink> links, int perElement, CancellationToken ct)
    {
        if (ids.Length == 0) return new Dictionary<Guid, FormFolderBadgesRow>();
        var own = links.Where(link => ids.Contains(link.TargetId));
        var folders = FoldersInTree();
        var rows = await (from target in targets
                          from folder in own.Where(link => link.TargetId == target)
                              .Join(folders, link => link.FolderId, row => row.Id, (_, row) => row)
                              .OrderBy(row => row.RootName).ThenBy(row => row.Level).ThenBy(row => row.Name).ThenBy(row => row.Id)
                              .Take(perElement)
                          orderby folder.RootName, folder.Level, folder.Name, folder.Id
                          select new
                          {
                              TargetId = target,
                              Badge = new FormFolderBadge(folder.Id, folder.Name, folder.Icon, folder.ParentName),
                              TotalCount = own.Count(link => link.TargetId == target),
                          }).ToListAsync(ct);
        return rows.GroupBy(row => row.TargetId).ToDictionary(group => group.Key,
            group => new FormFolderBadgesRow([.. group.Select(row => row.Badge)], group.First().TotalCount));
    }

    private static async Task<IReadOnlyDictionary<Guid, uint>> ListVersionsAsync(
        IReadOnlyCollection<Guid> targetIds, IQueryable<FolderLink> links, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(targetIds);
        Guid[] ids = [.. targetIds.Distinct()];
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ids.Length, PagedRequest.MaxPageSize, nameof(targetIds));
        if (ids.Length == 0) return new Dictionary<Guid, uint>();
        var rows = await links.Where(link => ids.Contains(link.TargetId)).ToListAsync(ct);
        var folderIds = rows.ToLookup(row => row.TargetId, row => row.FolderId);
        return ids.ToDictionary(id => id, id => FormFolderMembershipRevision.ToVersion(folderIds[id]));
    }

    private IQueryable<FormFolder> AllFolders()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolder>().AsNoTracking().Where(folder => folder.TenantId == tenantId);
    }

    // Cada carpeta con el nombre de su raíz y su nivel: el orden de los selectores y de los chips es la raíz y después lo de adentro.
    private IQueryable<FolderProjection> FoldersInTree() =>
        from folder in AllFolders()
        join parent in AllFolders() on folder.ParentFolderId equals parent.Id into parentGroup
        from parent in parentGroup.DefaultIfEmpty()
        select new FolderProjection
        {
            Id = folder.Id,
            ParentFolderId = folder.ParentFolderId,
            ParentName = parent != null ? parent.Name : null,
            Name = folder.Name,
            Icon = folder.Icon ?? FormIcon.Folder,
            SystemKey = folder.SystemKey,
            RootName = parent != null ? parent.Name : folder.Name,
            Level = folder.ParentFolderId == null ? 0 : 1,
        };

    private IQueryable<FolderLink> FormLinks()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolderForm>().AsNoTracking().Where(link => link.TenantId == tenantId)
            .Select(link => new FolderLink { TargetId = link.FormId, FolderId = link.FolderId });
    }

    private IQueryable<FolderLink> CatalogLinks()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormFolderCatalog>().AsNoTracking().Where(link => link.TenantId == tenantId)
            .Select(link => new FolderLink { TargetId = link.CatalogId, FolderId = link.FolderId });
    }

    private sealed class MenuFormProjection
    {
        public Guid FolderId { get; init; }
        public Guid FormId { get; init; }
        public string Name { get; init; } = string.Empty;
        public FormAudience Audience { get; init; }
        public bool HasPendingApproval { get; init; }
    }

    private sealed class FolderProjection
    {
        public Guid Id { get; init; }
        public Guid? ParentFolderId { get; init; }
        public string? ParentName { get; init; }
        public string Name { get; init; } = string.Empty;
        public string Icon { get; init; } = FormIcon.Folder;
        public string? SystemKey { get; init; }
        public string RootName { get; init; } = string.Empty;
        public int Level { get; init; }
    }

    /// <summary>El vínculo de un formulario o de un catálogo con una carpeta.</summary>
    private sealed class FolderLink
    {
        public Guid TargetId { get; init; }
        public Guid FolderId { get; init; }
    }

    private sealed class AssignableFormProjection
    {
        public Guid Id { get; init; }
        public string Name { get; init; } = string.Empty;
        public bool IsPublished { get; init; }
        public bool Assigned { get; init; }
    }
}
