using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Administración de carpetas de formularios y catálogos (`forms.manage`, E26).</summary>
public interface IFormFolderService
{
    Task<Result<FormFolderCreatedResponse>> CreateAsync(CreateFormFolderRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> UpdateAsync(UpdateFormFolderRequest request, CancellationToken ct);
    Task<Result<VersionResponse>> MoveAsync(MoveFormFolderRequest request, CancellationToken ct);
    Task<Result> DeleteAsync(DeleteFormFolderRequest request, CancellationToken ct);
}

/// <summary>Proyecciones de lectura de menú, panel, selector y detalle administrativo de carpetas (E26).</summary>
public interface IFormFolderQueryService
{
    Task<Result<FormFolderMenuResponse>> GetMenuAsync(CancellationToken ct);
    Task<Result<FormFolderPanelResponse>> GetPanelAsync(Guid folderId, CancellationToken ct);
    Task<Result<PagedResult<FormFolderOptionRow>>> ListOptionsAsync(ListFormFolderOptionsRequest request, CancellationToken ct);
    Task<Result<FormFolderDetailResponse>> GetDetailAsync(Guid folderId, CancellationToken ct);
    Task<Result<PagedResult<FormFolderFormOptionRow>>> ListAssignableFormsAsync(ListFormFolderFormsRequest request, CancellationToken ct);

    /// <summary>«¿Dónde abro Remito?»: los formularios que la persona puede abrir, con su carpeta y adónde lleva cada uno.</summary>
    Task<Result<PagedResult<FormFolderFormPlace>>> SearchMenuFormsAsync(SearchFormFolderMenuFormsRequest request, CancellationToken ct);
}

/// <summary>Asignación de pertenencia entre carpetas, formularios y catálogos (E26).</summary>
public interface IFormFolderAssignmentService
{
    Task<Result<VersionResponse>> UpdateFolderFormsAsync(UpdateFormFolderFormsRequest request, CancellationToken ct);
    Task<Result<FormAssignedFoldersResponse>> GetFormFoldersAsync(Guid formId, CancellationToken ct);
    Task<Result<FormAssignedFoldersResponse>> UpdateFormFoldersAsync(UpdateAssignedFoldersRequest request, CancellationToken ct);
    Task<Result<FormAssignedFoldersResponse>> GetCatalogFoldersAsync(Guid catalogId, CancellationToken ct);
    Task<Result<FormAssignedFoldersResponse>> UpdateCatalogFoldersAsync(UpdateAssignedFoldersRequest request, CancellationToken ct);
}
