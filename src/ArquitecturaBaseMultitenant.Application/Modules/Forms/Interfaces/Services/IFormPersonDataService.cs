using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>
/// Los datos de las personas de la organización (E16): el listado con «Lo usan», el alta, guardar uno con su versión y los catálogos
/// que pueden ser su fuente.
/// </summary>
public interface IFormPersonDataService
{
    Task<Result<PagedResult<FormPersonDataRow>>> ListAsync(ListFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<FormPersonDataRow>> CreateAsync(CreateFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<VersionResponse>> UpdateAsync(UpdateFormPersonDataRequest request, CancellationToken cancellationToken);
    Task<Result<PagedResult<FormPersonDataCatalogRow>>> ListCatalogsAsync(ListFormPersonDataLookupsRequest request,
        CancellationToken cancellationToken);
}
