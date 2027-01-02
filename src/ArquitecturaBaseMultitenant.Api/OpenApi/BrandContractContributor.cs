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
            ], authenticated: true);

        DescribeImages(document);

        if (document.Components?.Schemas is not { } schemas) return;
        if (Property(schemas, nameof(OrganizationBrandResponse), "revisions") is { } revisions)
            revisions.MaxItems = OrganizationBrandResponse.MaxRevisions;
        if (Property(schemas, nameof(OrganizationBrandResponse), "adjustments") is { } readAdjustments)
            readAdjustments.MaxItems = OrganizationBrandResponse.MaxAdjustments;
        if (Property(schemas, nameof(UpdateOrganizationBrandResponse), "adjustments") is { } writeAdjustments)
            writeAdjustments.MaxItems = OrganizationBrandResponse.MaxAdjustments;
    }

    private static void DescribeImages(OpenApiDocument document)
    {
        const string image = Path + "/images/{kind}";
        HttpContractError[] write =
        [
            E(400, ValidationError.ErrorCode), E(401, "Http.Unauthorized"), E(403, "Http.Forbidden"),
            E(404, TenantErrors.NotFoundCode), E(409, "General.ConcurrencyConflict"), E(500, "General.Unexpected"),
        ];
        HttpContractDocumentation.Describe(document, image + "/{key}", HttpMethod.Get,
            "Devuelve el logo o el ícono vigente a cualquier miembro, y la imagen anterior a quien puede ver la configuración. El navegador vuelve a preguntar en cada carga y recibe 304 si no cambió.",
            [E(400, ValidationError.ErrorCode), E(401, "Http.Unauthorized"), E(403, "Http.Forbidden"), E(404, BrandErrors.ImageNotFoundCode), E(500, "General.Unexpected")],
            authenticated: true);
        HttpContractDocumentation.Describe(document, image, HttpMethod.Put,
            "Guarda el logo o el ícono en el momento. El logo es PNG, JPEG o WebP y el ícono, un PNG cuadrado desde 64 píxeles, de hasta 1 MB y 4.000 píxeles de lado. La imagen se vuelve a dibujar sin datos escondidos y la que estaba queda como anterior.",
            [.. write, E(400, BrandErrors.ImageInvalidCode, "file"), E(413, BrandErrors.ImageTooLargeCode),
                E(429, BrandErrors.UploadBusyCode), E(429, BrandErrors.UploadQueueFullCode)], authenticated: true);
        HttpContractDocumentation.Describe(document, image, HttpMethod.Delete,
            "Quita la imagen puesta. Queda como anterior y se puede recuperar.", write, authenticated: true);
        HttpContractDocumentation.Describe(document, image + "/previous", HttpMethod.Post,
            "Vuelve a la imagen anterior y deja la puesta en su lugar.",
            [.. write, E(400, BrandErrors.PreviousImageMissingCode)], authenticated: true);
        HttpContractDocumentation.Describe(document, image + "/previous", HttpMethod.Delete,
            "Borra la imagen anterior para siempre.", [.. write, E(400, BrandErrors.PreviousImageMissingCode)], authenticated: true);
    }

    private static OpenApiSchema? Property(IDictionary<string, IOpenApiSchema> schemas, string schema, string property) =>
        schemas.TryGetValue(schema, out var value) && value is OpenApiSchema found && found.Properties?.TryGetValue(property, out var member) == true
            ? member as OpenApiSchema : null;

    private static HttpContractError E(int status, string code, string? field = null) =>
        HttpContractDocumentation.CoreError(status, code, field);
}
