using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>Publica los topes de colección, errores y reglas del contrato de marca de cada organización.</summary>
internal sealed class BrandContractContributor : IHttpContractContributor
{
    private const string Path = "/api/organization/brand";

    public void Describe(OpenApiDocument document)
    {
        HttpContractDocumentation.Describe(document, Path, HttpMethod.Get,
            "Devuelve los colores, la letra, los ajustes de contraste calculados y hasta diez versiones guardadas de la marca de la organización activa.",
            [
                E(401, "Http.Unauthorized"),
                E(403, "Http.Forbidden"),
                E(404, TenantErrors.NotFoundCode),
                E(500, "General.Unexpected"),
                E(501, ContractErrors.NotImplementedCode),
            ], authenticated: true);

        HttpContractDocumentation.Describe(document, Path, HttpMethod.Put,
            "Guarda los colores y la letra de la marca de la organización activa. Un color legible o corregido nunca se rechaza; solo fallan un código mal escrito o una letra desconocida.",
            [
                E(400, ValidationError.ErrorCode),
                E(400, BrandErrors.ColorInvalidCode, "colors.{piece}"),
                E(400, BrandErrors.FontUnknownCode, "font"),
                E(401, "Http.Unauthorized"),
                E(403, "Http.Forbidden"),
                E(404, TenantErrors.NotFoundCode),
                E(409, "General.ConcurrencyConflict"),
                E(500, "General.Unexpected"),
                E(501, ContractErrors.NotImplementedCode),
            ], authenticated: true);

        if (document.Components?.Schemas is not { } schemas) return;
        if (Property(schemas, nameof(OrganizationBrandResponse), "revisions") is { } revisions)
            revisions.MaxItems = OrganizationBrandResponse.MaxRevisions;
        if (Property(schemas, nameof(OrganizationBrandResponse), "adjustments") is { } readAdjustments)
            readAdjustments.MaxItems = OrganizationBrandResponse.MaxAdjustments;
        if (Property(schemas, nameof(UpdateOrganizationBrandResponse), "adjustments") is { } writeAdjustments)
            writeAdjustments.MaxItems = OrganizationBrandResponse.MaxAdjustments;
    }

    private static OpenApiSchema? Property(IDictionary<string, IOpenApiSchema> schemas, string schema, string property) =>
        schemas.TryGetValue(schema, out var value) && value is OpenApiSchema found && found.Properties?.TryGetValue(property, out var member) == true
            ? member as OpenApiSchema : null;

    private static HttpContractError E(int status, string code, string? field = null) =>
        HttpContractDocumentation.CoreError(status, code, field);
}
