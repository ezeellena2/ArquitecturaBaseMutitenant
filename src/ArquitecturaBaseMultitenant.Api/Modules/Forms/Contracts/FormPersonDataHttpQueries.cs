using ArquitecturaBaseMultitenant.Application.Models.OrganizationUsers;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>
/// El listado de los datos de las personas (E16): <c>sort</c> es name, key, type, catalogName o status, con <c>-</c> delante el
/// otro sentido (264); sin él, en su posición.
/// </summary>
public sealed record FormPersonDataListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, FormPersonDataStatusFilter? Status);

/// <summary>
/// La tabla de valores de las personas (E16): <c>status</c> es el de la persona, como en Usuarios; <c>sort</c> es name o attribute,
/// con <c>-</c> delante el otro sentido, y <c>sortAttributeId</c> es el dato que ordena con attribute (264).
/// </summary>
public sealed record FormPersonDataValuesHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, OrganizationUserState? Status,
    Guid? SortAttributeId);

/// <summary>Los catálogos para la fuente de un dato, los datos para un filtro y las opciones de un dato (E16): paginados, con búsqueda.</summary>
public sealed record FormPersonDataLookupHttpQuery(int? Page, int? PageSize, string? Search);
