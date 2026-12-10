namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>Roles, empresas, etiquetas y ejemplos: paginados, con búsqueda; <c>sort</c> solo acepta name.</summary>
public record FormCatalogLookupHttpQuery(int? Page, int? PageSize, string? Search, string? Sort);

/// <summary>Personas o clientes de ejemplo. El parámetro repetible <c>ids</c> admite hasta 100 identidades.</summary>
public sealed record FormCatalogSampleHttpQuery(int? Page, int? PageSize, string? Search, string? Sort, IReadOnlyList<Guid>? Ids)
    : FormCatalogLookupHttpQuery(Page, PageSize, Search, Sort);
