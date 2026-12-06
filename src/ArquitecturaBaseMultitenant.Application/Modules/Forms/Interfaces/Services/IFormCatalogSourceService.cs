using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Las fuentes de los catálogos con filtros (E12, §4 y §4b): la definición de «Miembros», sus roles y empresas, las etiquetas de
/// los contactos, las personas y los clientes de ejemplo, la vista previa y, con los filtros por destinatario de una pregunta (E16),
/// «Como si lo recibiera» y el máximo por persona. Solo lee.
/// </summary>
public interface IFormCatalogSourceService
{
    Task<Result<FormCatalogSourceResponse>> GetMembersSourceAsync(CancellationToken cancellationToken);
    Task<Result<PagedResult<FormCatalogReference>>> ListRolesAsync(ListFormCatalogLookupsRequest request, CancellationToken cancellationToken);
    Task<Result<PagedResult<FormCatalogReference>>> ListCompaniesAsync(ListFormCatalogLookupsRequest request, CancellationToken cancellationToken);
    Task<Result<PagedResult<FormCatalogTagRow>>> ListContactTagsAsync(ListFormCatalogLookupsRequest request, CancellationToken cancellationToken);
    Task<Result<PagedResult<FormCatalogSampleMemberRow>>> ListSampleMembersAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken);
    Task<Result<FormCatalogSampleContactsResponse>> ListSampleContactsAsync(ListFormCatalogLookupsRequest request,
        CancellationToken cancellationToken);
    Task<Result<FormCatalogPreviewResponse>> PreviewAsync(FormCatalogPreviewRequest request, CancellationToken cancellationToken);

    /// <summary>«Como si lo recibiera» de una pregunta con sus filtros sin guardar (E16, B9). No escribe ni toma bloqueos.</summary>
    Task<Result<FormCatalogOfferPreviewResponse>> PreviewOfferAsync(FormCatalogOfferPreviewRequest request, CancellationToken cancellationToken);

    /// <summary>El máximo por persona y las personas sin el dato con los filtros sin guardar (E16, B9, precisión 7). No escribe.</summary>
    Task<Result<FormCatalogOfferMaximumsResponse>> GetOfferMaximumsAsync(FormCatalogOfferMaximumsRequest request,
        CancellationToken cancellationToken);
}
