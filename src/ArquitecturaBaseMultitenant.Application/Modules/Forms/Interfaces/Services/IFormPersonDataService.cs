using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Los datos de las personas de la organización (E16): el listado con «Lo usan», el alta, guardar uno con su versión y los catálogos
/// que pueden ser su fuente (B3); la tabla de valores, la pestaña «Datos» de una persona y guardar sus valores (B4).
/// </summary>
public interface IFormPersonDataService
{
    Task<Result<PagedResult<FormPersonDataRow>>> ListAsync(ListFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<FormPersonDataRow>> CreateAsync(CreateFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<VersionResponse>> UpdateAsync(UpdateFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<PagedResult<FormPersonDataCatalogRow>>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request,
        CancellationToken cancellationToken);

    /// <summary>Los datos activos de tipo catálogo, para el «Dato de la persona» de un filtro según quien lo recibe (B12).</summary>
    Task<Result<PagedResult<FormPersonDataOptionRow>>> ListOptionsAsync(ListFormPersonDataLookupsRequest request,
        CancellationToken cancellationToken);

    /// <summary>La tabla de valores de las personas (B4), ordenada por la persona o por un dato activo.</summary>
    Task<Result<PagedResult<FormPersonDataValuesRow>>> ListValuesAsync(ListFormPersonDataValuesRequest request,
        CancellationToken cancellationToken);

    /// <summary>Las opciones activas de la fuente de un dato activo de catálogo, para cargarlo en la pestaña «Datos» (B4).</summary>
    Task<Result<PagedResult<FormPersonDataChoiceRow>>> ListChoicesAsync(Guid personDataId, ListFormPersonDataLookupsRequest request,
        CancellationToken cancellationToken);

    /// <summary>La pestaña «Datos» de una persona (B4): los datos activos, sus valores y la versión de su fila.</summary>
    Task<Result<FormMemberPersonDataResponse>> GetMemberAsync(Guid memberId, CancellationToken cancellationToken);

    /// <summary>Guarda los valores de una persona por delta con la versión leída (B4).</summary>
    Task<Result<VersionResponse>> UpdateMemberAsync(UpdateMemberPersonDataRequest request, CancellationToken cancellationToken);
}
