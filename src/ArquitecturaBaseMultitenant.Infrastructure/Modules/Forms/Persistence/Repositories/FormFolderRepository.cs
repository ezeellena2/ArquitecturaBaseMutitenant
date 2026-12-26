using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>
/// Escritura y bloqueos ordenados de carpetas y sus vínculos dentro de la UoW (E26). Respeta el orden global acíclico:
/// (2) FormDefinitionStates → (3) FormCatalogs → (4) organización de carpetas → (5) filas de FormFolders ordenadas por Id.
/// </summary>
internal sealed class FormFolderRepository(ApplicationDbContext context, ITenantContext tenantContext) : IFormFolderRepository
{
    public Task LockOrganizationAsync(CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([OrganizationLockKey(RequireTenant())], ct);

    public async Task<IReadOnlyDictionary<Guid, FormFolder>> LockFoldersAsync(IReadOnlyCollection<Guid> folderIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(folderIds);
        var tenantId = RequireTenant();
        Guid[] requested = [.. folderIds.Where(id => id != Guid.Empty).Distinct()];
        if (requested.Length == 0) return new Dictionary<Guid, FormFolder>();

        // Quien mueve o borra carpetas toma la organización entera: con ella compartida, la que contiene a cada una no cambia entre
        // esta lectura y el bloqueo de las filas.
        await context.AcquireSharedAdvisoryLockAsync(OrganizationLockKey(tenantId), ct);
        var parentIds = await context.Set<FormFolder>().AsNoTracking()
            .Where(folder => folder.TenantId == tenantId && requested.Contains(folder.Id) && folder.ParentFolderId != null)
            .Select(folder => folder.ParentFolderId!.Value)
            .ToListAsync(ct);
        Guid[] sorted = [.. requested.Concat(parentIds).Distinct().Order()];
        return await context.Set<FormFolder>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormFolders"
            WHERE "TenantId" = {tenantId} AND "Id" = ANY({sorted})
            ORDER BY "Id" FOR UPDATE
            """).ToDictionaryAsync(folder => folder.Id, ct);
    }

    public async Task<IReadOnlyList<Guid>> LockExistingFormIdsAsync(IReadOnlyCollection<Guid> formIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        var tenantId = RequireTenant();
        Guid[] sorted = [.. formIds.Where(id => id != Guid.Empty).Distinct().Order()];
        if (sorted.Length == 0) return [];

        // FOR SHARE espera a quien borra el formulario o reemplaza todas sus carpetas (FOR UPDATE), y deja que dos carpetas lo
        // sumen a la vez.
        await context.Database.SqlQuery<Guid>($"""
            SELECT "DefinitionId" AS "Value" FROM tenant."FormDefinitionStates"
            WHERE "TenantId" = {tenantId} AND "DefinitionId" = ANY({sorted})
            ORDER BY "DefinitionId" FOR SHARE
            """).ToArrayAsync(ct);

        return await context.Set<FormDefinition>().AsNoTracking()
            .Where(definition => definition.TenantId == tenantId && sorted.Contains(definition.Id))
            .OrderBy(definition => definition.Id)
            .Select(definition => definition.Id)
            .ToListAsync(ct);
    }

    public async Task<bool> LockCatalogForShareAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        if (catalogId == Guid.Empty) return false;

        await context.AcquireAdvisoryLocksAsync([FormCatalogRepository.LockKey(tenantId, catalogId)], ct);
        var locked = await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM tenant."FormCatalogs"
            WHERE "TenantId" = {tenantId} AND "Id" = {catalogId}
            ORDER BY "Id" FOR KEY SHARE
            """).ToArrayAsync(ct);
        return locked.Length > 0;
    }

    public Task<int> CountAsync(CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormFolder>().AsNoTracking().CountAsync(folder => folder.TenantId == tenantId, ct);
    }

    public Task<FormFolder?> FindBySystemKeyAsync(string systemKey, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormFolder>()
            .SingleOrDefaultAsync(folder => folder.TenantId == tenantId && folder.SystemKey == systemKey, ct);
    }

    public Task<FormFolder?> FindRootByNormalizedNameAsync(string normalizedName, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormFolder>()
            .SingleOrDefaultAsync(folder => folder.TenantId == tenantId && folder.ParentFolderId == null && folder.NameNormalized == normalizedName, ct);
    }

    public Task<bool> ExistsNameInParentAsync(Guid? parentFolderId, string normalizedName, Guid? excludeFolderId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormFolder>().AsNoTracking().AnyAsync(folder =>
            folder.TenantId == tenantId
            && folder.ParentFolderId == parentFolderId
            && folder.NameNormalized == normalizedName
            && (excludeFolderId == null || folder.Id != excludeFolderId.Value), ct);
    }

    public async Task<IReadOnlyList<Guid>> ListSubfolderIdsAsync(Guid parentFolderId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormFolder>().AsNoTracking()
            .Where(folder => folder.TenantId == tenantId && folder.ParentFolderId == parentFolderId)
            .Select(folder => folder.Id)
            .ToListAsync(ct);
    }

    public Task<bool> HasSubfoldersAsync(Guid folderId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormFolder>().AsNoTracking()
            .AnyAsync(folder => folder.TenantId == tenantId && folder.ParentFolderId == folderId, ct);
    }

    public async Task<IReadOnlyList<Guid>> ListFolderIdsForFormAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormFolderForm>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.FormId == formId)
            .OrderBy(link => link.FolderId)
            .Select(link => link.FolderId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormFolderForm>> ListFormLinksInFolderAsync(Guid folderId, IReadOnlyCollection<Guid> formIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(formIds);
        var tenantId = RequireTenant();
        if (formIds.Count == 0) return [];
        return await context.Set<FormFolderForm>()
            .Where(link => link.TenantId == tenantId && link.FolderId == folderId && formIds.Contains(link.FormId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormFolderForm>> ListFormLinksForFormAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormFolderForm>()
            .Where(link => link.TenantId == tenantId && link.FormId == formId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListFolderIdsForCatalogAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormFolderCatalog>().AsNoTracking()
            .Where(link => link.TenantId == tenantId && link.CatalogId == catalogId)
            .OrderBy(link => link.FolderId)
            .Select(link => link.FolderId)
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormFolderCatalog>> ListCatalogLinksForCatalogAsync(Guid catalogId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormFolderCatalog>()
            .Where(link => link.TenantId == tenantId && link.CatalogId == catalogId)
            .ToListAsync(ct);
    }

    public void Add(FormFolder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _ = RequireTenant();
        context.Set<FormFolder>().Add(folder);
    }

    public void MarkUpdated(FormFolder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _ = RequireTenant();
        context.Entry(folder).Property(f => f.ModifiedAtUtc).IsModified = true;
    }

    public void Remove(FormFolder folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _ = RequireTenant();
        context.Set<FormFolder>().Remove(folder);
    }

    public void AddFormLink(FormFolderForm link)
    {
        ArgumentNullException.ThrowIfNull(link);
        _ = RequireTenant();
        context.Set<FormFolderForm>().Add(link);
    }

    public void RemoveFormLinks(IEnumerable<FormFolderForm> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        _ = RequireTenant();
        context.Set<FormFolderForm>().RemoveRange(links);
    }

    public void AddCatalogLink(FormFolderCatalog link)
    {
        ArgumentNullException.ThrowIfNull(link);
        _ = RequireTenant();
        context.Set<FormFolderCatalog>().Add(link);
    }

    public void RemoveCatalogLinks(IEnumerable<FormFolderCatalog> links)
    {
        ArgumentNullException.ThrowIfNull(links);
        _ = RequireTenant();
        context.Set<FormFolderCatalog>().RemoveRange(links);
    }

    private static string OrganizationLockKey(Guid tenantId) => AdvisoryLockKeys.For(tenantId, "forms-folders-org", "all");

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
