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
    /// Lo que muestran los diálogos de dar de baja y de borrar, leído al abrirlos (E17): los envíos abiertos de todas sus versiones y el
    /// vencimiento más lejano, las respuestas (<c>null</c> sin <c>formrecords.read</c>) y, de uno dado de baja, el retiro de WhatsApp.
    /// El canal se lee fuera de toda transacción; un formulario borrado, ajeno o inexistente responde <c>Forms.Definition.NotFound</c>.
    /// </summary>
    Task<Result<FormLifecycleResponse>> GetLifecycleAsync(Guid formId, CancellationToken cancellationToken);

    /// <summary>
    /// Borra el formulario (E17), lógico: solo sin respuestas, sin envíos abiertos ni respuestas en proceso y sin una publicación en
    /// curso. Conserva sus versiones y deja el prefijo reservado; un formulario borrado responde <c>Forms.Definition.NotFound</c>.
    /// </summary>
    Task<Result> DeleteAsync(DeleteFormRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Lo que se propone para copiarlo (E17): «&lt;nombre&gt; (copia)» en la cultura del pedido, cortado con «…» para entrar en 80, y el
    /// primer prefijo libre desde el del original, contando los borrados.
    /// </summary>
    Task<Result<FormCopyProposalResponse>> ProposeCopyAsync(Guid formId, CancellationToken cancellationToken);

    /// <summary>
    /// Copia el formulario (E17): uno nuevo en borrador con el borrador idéntico al del original, sin versiones, publicaciones ni
    /// respuestas; también de uno dado de baja. Un prefijo ocupado, también por uno borrado, da <c>Forms.Definition.PrefixTaken</c>.
    /// </summary>
    Task<Result<FormDetailResponse>> CopyAsync(CopyFormRequest request, CancellationToken cancellationToken);
}
