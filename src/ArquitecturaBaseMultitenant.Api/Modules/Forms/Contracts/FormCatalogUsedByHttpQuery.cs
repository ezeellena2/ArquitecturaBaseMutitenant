namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

/// <summary>El listado paginado «Lo usan» de un catálogo (E14, §5): <c>sort</c> es <c>name</c>, con <c>-</c> delante el otro sentido.</summary>
public sealed record FormCatalogUsedByHttpQuery(int? Page, int? PageSize, string? Search, string? Sort);
