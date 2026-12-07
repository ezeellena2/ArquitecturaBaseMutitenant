using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Diseño de formularios de la organización: listado, resumen, detalle, alta y guardado de borrador (E14, B3).</summary>
public interface IFormDefinitionService
{
    Task<Result<PagedResult<FormSummaryResponse>>> ListAsync(ListFormsRequest request, CancellationToken cancellationToken);

    /// <summary>La lista de quien ve respuestas sin <c>forms.read</c>: solo los publicados, con el nombre de su versión activa (E15, 79).</summary>
    Task<Result<PagedResult<FormOverviewResponse>>> ListOverviewAsync(ListFormOverviewRequest request,
        CancellationToken cancellationToken);

    Task<Result<FormFilterCountsResponse>> GetFilterCountsAsync(CancellationToken cancellationToken);

    Task<Result<FormDetailResponse>> GetAsync(Guid formId, CancellationToken cancellationToken);

    Task<Result<FormDetailResponse>> CreateAsync(CreateFormRequest request, CancellationToken cancellationToken);

    Task<Result<FormDraftUpdatedResponse>> UpdateDraftAsync(UpdateFormDraftRequest request, CancellationToken cancellationToken);

    Task<Result<FormPreviewLinkResponse>> GetPreviewAsync(Guid formId, Guid versionId, CancellationToken cancellationToken);

    /// <summary>
    /// Da de baja el formulario (E17): guarda quién y cuándo en la fila de estado y deja de ofrecerlo. Conserva la versión activa, la
    /// numeración y los envíos abiertos; no lleva <c>version</c>, porque lo protege el estado bajo su bloqueo.
    /// </summary>
    Task<Result<FormDeactivationResponse>> DeactivateAsync(Guid formId, CancellationToken cancellationToken);

    /// <summary>
    /// Borra el formulario (E17), lógico: solo sin respuestas, sin envíos abiertos ni respuestas en proceso y sin una publicación en
    /// curso. Conserva sus versiones y deja el prefijo reservado; un formulario borrado responde <c>Forms.Definition.NotFound</c>.
    /// </summary>
    Task<Result> DeleteAsync(DeleteFormRequest request, CancellationToken cancellationToken);
}
