using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Diseño de formularios de la organización: listado, resumen, detalle, alta y guardado de borrador (E14, B3).</summary>
public interface IFormDefinitionService
{
    Task<Result<PagedResult<FormSummaryResponse>>> ListAsync(ListFormsRequest request, CancellationToken cancellationToken);

    Task<Result<FormFilterCountsResponse>> GetFilterCountsAsync(CancellationToken cancellationToken);

    Task<Result<FormDetailResponse>> GetAsync(Guid formId, CancellationToken cancellationToken);

    Task<Result<FormDetailResponse>> CreateAsync(CreateFormRequest request, CancellationToken cancellationToken);

    Task<Result<FormDraftUpdatedResponse>> UpdateDraftAsync(UpdateFormDraftRequest request, CancellationToken cancellationToken);

    Task<Result<FormPreviewLinkResponse>> GetPreviewAsync(Guid formId, Guid versionId, CancellationToken cancellationToken);
}
