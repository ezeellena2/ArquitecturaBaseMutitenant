using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Proyecciones de solo lectura de carpetas: menú lateral, panel de carpeta raíz, selector de filtros/asignación y detalle
/// administrativo (E26). Separa la visibilidad de navegación (CM5) del listado administrativo de formularios y catálogos.
/// </summary>
internal sealed class FormFolderQueryService(
    IFormFolderReader reader,
    ICurrentUser currentUser,
    IPermissionService permissions,
    FormApprovalAccessGuard approvalAccess,
    IRequestValidator validator,
    TimeProvider clock,
    ILogger<FormFolderQueryService> logger) : IFormFolderQueryService
{
    private static readonly Error Forbidden = Error.Forbidden("Http.Forbidden", "You do not have permission to view form folders.");

    public Task<Result<FormFolderMenuResponse>> GetMenuAsync(CancellationToken ct) =>
        OperationLog.RunAsync<FormFolderMenuResponse>(logger, clock, "GetFormFolderMenu", async () =>
        {
            var granted = await GetEffectivePermissionsAsync(ct);
            if (granted.IsFailure) return granted.Error;

            var visibility = await BuildMenuVisibilityAsync(granted.Value, ct);
            if (visibility.IsFailure) return visibility.Error;

            var all = await reader.ListAllMetaAsync(ct);
            var roots = all.Where(folder => folder.ParentFolderId is null).ToList();
            if (visibility.Value.CanManageFolders)
                return new FormFolderMenuResponse(true, [.. roots.Select(ToMenuRoot)]);

            var withForms = (await reader.ListFolderIdsWithVisibleFormsAsync(visibility.Value, ct)).ToHashSet();
            var visibleRootIds = all.Where(folder => withForms.Contains(folder.Id))
                .Select(folder => folder.ParentFolderId ?? folder.Id).ToHashSet();
            return new FormFolderMenuResponse(false, [.. roots.Where(root => visibleRootIds.Contains(root.Id)).Select(ToMenuRoot)]);
        });

    public Task<Result<FormFolderPanelResponse>> GetPanelAsync(Guid folderId, CancellationToken ct) =>
        OperationLog.RunAsync<FormFolderPanelResponse>(logger, clock, "GetFormFolderPanel", async () =>
        {
            var granted = await GetEffectivePermissionsAsync(ct);
            if (granted.IsFailure) return granted.Error;

            var visibility = await BuildMenuVisibilityAsync(granted.Value, ct);
            if (visibility.IsFailure) return visibility.Error;

            var all = await reader.ListAllMetaAsync(ct);
            var root = all.SingleOrDefault(folder => folder.Id == folderId && folder.ParentFolderId is null);
            if (root is null) return FormFolderErrors.NotFound;

            var subfolders = all.Where(folder => folder.ParentFolderId == root.Id).ToList();
            Guid[] treeIds = [root.Id, .. subfolders.Select(sub => sub.Id)];
            var totals = await reader.ListVisibleFormCountsAsync(visibility.Value, treeIds, ct);
            if (!visibility.Value.CanManageFolders && totals.Count == 0) return FormFolderErrors.NotFound;

            var visibleForms = await reader.ListVisibleMenuFormsAsync(visibility.Value, [.. totals.Keys], FormsPerFolder([.. totals.Values]), ct);
            var byFolder = visibleForms.ToLookup(row => row.FolderId, row => new FormFolderMenuFormItem(row.FormId, row.Name,
                FormFolderAccessPolicy.ResolveOpenTarget(row.Audience, row.HasPendingApproval, visibility.Value),
                FormFolderAccessPolicy.CanAddRecord(row.Audience, visibility.Value)));

            int? catalogCount = visibility.Value.CanManageFolders && granted.Value.Contains(Permissions.Forms.CatalogsRead)
                ? await reader.CountCatalogsInFoldersAsync(treeIds, ct)
                : null;

            FormFolderMenuFormItem[] rootForms = [.. byFolder[root.Id]];
            var rootTotal = totals.GetValueOrDefault(root.Id);
            return new FormFolderPanelResponse(
                root.Id, root.Name, root.Icon, root.SystemKey, root.Version,
                visibility.Value.CanManageFolders, catalogCount,
                rootForms, rootTotal, rootTotal > rootForms.Length,
                [.. subfolders.Where(sub => visibility.Value.CanManageFolders || totals.ContainsKey(sub.Id))
                    .Select(sub => ToPanelSubfolder(sub, [.. byFolder[sub.Id]], totals.GetValueOrDefault(sub.Id)))]);
        });

    public Task<Result<PagedResult<FormFolderOptionRow>>> ListOptionsAsync(ListFormFolderOptionsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormFolderOptionRow>>(logger, clock, "ListFormFolderOptions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var granted = await GetEffectivePermissionsAsync(ct);
            if (granted.IsFailure) return granted.Error;

            var visibility = await BuildOptionVisibilityAsync(request, granted.Value, ct);
            if (visibility.IsFailure) return visibility.Error;

            return await reader.ListOptionsAsync(request, visibility.Value, ct);
        });
    }

    public Task<Result<FormFolderDetailResponse>> GetDetailAsync(Guid folderId, CancellationToken ct) =>
        OperationLog.RunAsync<FormFolderDetailResponse>(logger, clock, "GetFormFolderDetail", async () =>
        {
            var all = await reader.ListAllMetaAsync(ct);
            var folder = all.SingleOrDefault(item => item.Id == folderId);
            if (folder is null) return FormFolderErrors.NotFound;

            var counts = await reader.FindDetailCountsAsync(folderId, ct);
            if (counts is null) return FormFolderErrors.NotFound;

            var parentName = folder.ParentFolderId is { } parentId
                ? all.SingleOrDefault(item => item.Id == parentId)?.Name
                : null;

            return new FormFolderDetailResponse(
                folder.Id, folder.ParentFolderId, parentName, folder.Name, folder.Icon, folder.SystemKey, folder.Version,
                counts.SubfolderCount, counts.FormCount, counts.CatalogCount, counts.DirectFormCount, counts.DirectCatalogCount,
                CanMove: folder.SystemKey is null && counts.SubfolderCount == 0,
                CanDelete: folder.SystemKey is null);
        });

    public Task<Result<PagedResult<FormFolderFormOptionRow>>> ListAssignableFormsAsync(ListFormFolderFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormFolderFormOptionRow>>(logger, clock, "ListFormFolderAssignableForms", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (!await reader.ExistsAsync(request.FolderId, ct)) return FormFolderErrors.NotFound;

            return await reader.ListAssignableFormsAsync(request, ct);
        });
    }

    public Task<Result<PagedResult<FormFolderFormPlace>>> SearchMenuFormsAsync(SearchFormFolderMenuFormsRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return OperationLog.RunAsync<PagedResult<FormFolderFormPlace>>(logger, clock, "SearchFormFolderMenuForms", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;

            var granted = await GetEffectivePermissionsAsync(ct);
            if (granted.IsFailure) return granted.Error;

            var visibility = await BuildMenuVisibilityAsync(granted.Value, ct);
            if (visibility.IsFailure) return visibility.Error;

            var page = await reader.SearchVisibleMenuFormsAsync(request, visibility.Value, ct);
            return page.Map(row => new FormFolderFormPlace(row.FormId, row.Name,
                row.FolderId, row.FolderName, row.ParentFolderId, row.ParentFolderName,
                FormFolderAccessPolicy.ResolveOpenTarget(row.Audience, row.HasPendingApproval, visibility.Value),
                FormFolderAccessPolicy.CanAddRecord(row.Audience, visibility.Value)));
        });
    }

    private async Task<Result<HashSet<string>>> GetEffectivePermissionsAsync(CancellationToken ct)
    {
        if (currentUser.IntegrationCredentialId is { } credentialId)
        {
            var business = await permissions.GetIntegrationPermissionsAsync(credentialId, ct);
            return new HashSet<string>(business.Assigned, StringComparer.Ordinal);
        }

        if (currentUser.UserId is not { } userId || userId == Guid.Empty) return AccessErrors.Wrong;
        var list = await permissions.GetOrganizationPermissionsAsync(userId, ct);
        return new HashSet<string>(list, StringComparer.Ordinal);
    }

    private async Task<Result<FormFolderMenuVisibility>> BuildMenuVisibilityAsync(HashSet<string> granted, CancellationToken ct)
    {
        if (!FormFolderAccessPolicy.CanUseMenu(granted)) return Forbidden;

        var canReadRecords = granted.Contains(Permissions.Forms.RecordsRead);
        var canDecideApprovals = granted.Contains(Permissions.Forms.ApprovalsDecide);

        // Una credencial de integración no es una persona: no tiene respuestas propias ni aprobaciones para decidir.
        var memberId = currentUser.IntegrationCredentialId is null ? currentUser.UserId : null;
        var approvalViewer = canDecideApprovals && !canReadRecords && memberId is { } userId
            ? await approvalAccess.FindViewerAsync(userId, canReadRecords: false, ct)
            : null;

        return new FormFolderMenuVisibility(granted.Contains(Permissions.Forms.Manage), granted.Contains(Permissions.Forms.Read),
            canReadRecords, granted.Contains(Permissions.Forms.RecordsCreate), canDecideApprovals, approvalViewer, memberId);
    }

    private async Task<Result<FormFolderOptionVisibility>> BuildOptionVisibilityAsync(
        ListFormFolderOptionsRequest request, HashSet<string> granted, CancellationToken ct)
    {
        var canManageFolders = granted.Contains(Permissions.Forms.Manage);
        if (request.RootsOnly && !canManageFolders) return Forbidden;

        var canManageCatalogs = granted.Contains(Permissions.Forms.CatalogsManage);
        var canReadCatalogs = granted.Contains(Permissions.Forms.CatalogsRead);
        var hasAnyFormPermission = FormFolderAccessPolicy.CanUseMenu(granted);

        if (!hasAnyFormPermission && !canReadCatalogs && !canManageCatalogs) return Forbidden;
        if (canManageFolders || canManageCatalogs) return new FormFolderOptionVisibility(FormFolderOptionVisibilityMode.All);

        if (string.Equals(request.Scope, "catalogs", StringComparison.OrdinalIgnoreCase))
            return canReadCatalogs ? new FormFolderOptionVisibility(FormFolderOptionVisibilityMode.WithCatalogsOnly) : Forbidden;

        if (string.Equals(request.Scope, "forms", StringComparison.OrdinalIgnoreCase))
        {
            var formVisibility = await BuildMenuVisibilityAsync(granted, ct);
            return formVisibility.IsFailure ? formVisibility.Error
                : new FormFolderOptionVisibility(FormFolderOptionVisibilityMode.WithVisibleFormsOnly, formVisibility.Value);
        }

        if (!hasAnyFormPermission) return new FormFolderOptionVisibility(FormFolderOptionVisibilityMode.WithCatalogsOnly);

        var combined = await BuildMenuVisibilityAsync(granted, ct);
        return combined.IsFailure ? combined.Error
            : new FormFolderOptionVisibility(FormFolderOptionVisibilityMode.WithVisibleFormsOnly, combined.Value, canReadCatalogs);
    }

    /// <summary>
    /// Cuántos formularios trae cada carpeta del panel: 100, o los que entren para que el panel entero no pase de
    /// <see cref="FormFolderLimits.MaxPanelForms"/>. Con 500 carpetas llenas quedan 4 por carpeta.
    /// </summary>
    private static int FormsPerFolder(int[] totals)
    {
        var perFolder = FormFolderLimits.MaxMenuFormsPerFolder;
        while (perFolder > 1 && totals.Sum(total => Math.Min(total, perFolder)) > FormFolderLimits.MaxPanelForms) perFolder--;
        return perFolder;
    }

    private static FormFolderPanelSubfolderItem ToPanelSubfolder(FormFolderMetaRow folder, FormFolderMenuFormItem[] forms, int total) =>
        new(folder.Id, folder.Name, folder.Icon, folder.SystemKey, folder.Version, forms, total, total > forms.Length);

    private static FormFolderMenuRootItem ToMenuRoot(FormFolderMetaRow row) =>
        new(row.Id, row.Name, row.Icon, row.SystemKey, row.Version);
}
