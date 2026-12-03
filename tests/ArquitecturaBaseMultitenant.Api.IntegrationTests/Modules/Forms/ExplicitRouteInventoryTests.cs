namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

public sealed partial class ExplicitRouteInventoryTests
{
    static partial void AddFormsRoutes(List<string> routes) => routes.AddRange(
    [
        "GET /api/organization/forms",
        "GET /api/organization/forms/filter-counts",
        "POST /api/organization/forms",
        "GET /api/organization/forms/{id:guid}",
        "PUT /api/organization/forms/{id:guid}/draft",
        "POST /api/organization/forms/{id:guid}/publication-checks",
        "POST /api/organization/forms/{id:guid}/publications",
        "GET /api/organization/forms/{id:guid}/publications/{publicationid:guid}",
        "POST /api/organization/forms/{id:guid}/publications/{publicationid:guid}/check",
        "POST /api/organization/forms/{id:guid}/publications/{publicationid:guid}/resolution",
        "POST /api/organization/forms/{id:guid}/publications/{publicationid:guid}/discard",
        "GET /api/organization/forms/{id:guid}/versions/{versionid:guid}/preview",
        "GET /api/organization/forms/catalogs",
        "POST /api/organization/forms/catalogs",
        "GET /api/organization/forms/catalogs/filter-counts",
        "GET /api/organization/forms/catalogs/{id:guid}",
        "PUT /api/organization/forms/catalogs/{id:guid}",
        "GET /api/organization/forms/catalogs/{id:guid}/items",
        "GET /api/organization/forms/catalogs/{id:guid}/used-by",
        "POST /api/organization/forms/catalogs/{id:guid}/imports/previews",
        "POST /api/organization/forms/catalogs/{id:guid}/imports",
        "GET /api/organization/forms/catalogs/{id:guid}/export",
        "GET /api/organization/forms/catalogs/template",
        "GET /api/organization/forms/catalogs/sources/members",
        "GET /api/organization/forms/catalogs/sources/members/roles",
        "GET /api/organization/forms/catalogs/sources/members/companies",
        "GET /api/organization/forms/catalogs/sources/contacts/tags",
        "GET /api/organization/forms/catalogs/sample-members",
        "GET /api/organization/forms/catalogs/sample-contacts",
        "POST /api/organization/forms/catalogs/previews",
    ]);
}
