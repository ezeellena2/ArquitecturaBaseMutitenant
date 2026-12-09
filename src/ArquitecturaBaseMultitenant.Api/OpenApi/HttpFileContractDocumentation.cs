using System.Text.Json.Nodes;
using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>Documenta los bytes y encabezados de descargas privadas de archivos guardados.</summary>
internal static class HttpFileContractDocumentation
{
    public static void Describe(OpenApiOperation operation, bool thumbnail, bool ranges = false)
    {
        var mediaType = thumbnail ? "image/jpeg" : "application/octet-stream";
        DescribeResponse(operation, "200", mediaType, ranges);
        if (ranges) DescribeResponse(operation, "206", mediaType, ranges: true);
    }

    private static void DescribeResponse(OpenApiOperation operation, string status, string mediaType, bool ranges)
    {
        if (operation.Responses?.TryGetValue(status, out var value) != true || value is not OpenApiResponse response) return;
        response.Content = new Dictionary<string, OpenApiMediaType>
        {
            [mediaType] = new() { Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "binary" } },
        };
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers["Content-Disposition"] = Header("inline o attachment según el uso, con nombre de archivo UTF-8 (filename*).");
        response.Headers["Cache-Control"] = Header("El navegador no guarda los bytes privados.", "no-store");
        response.Headers["X-Content-Type-Options"] = Header("El navegador respeta el tipo comprobado.", "nosniff");
        if (ranges) response.Headers["Accept-Ranges"] = Header("Los originales de audio y video admiten rangos en bytes.", "bytes");
        if (status == "206") response.Headers["Content-Range"] = Header("Rango de bytes devuelto del archivo.");
    }

    private static OpenApiHeader Header(string description, string? value = null) => new()
    {
        Description = description,
        Schema = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = value is null ? null : [JsonValue.Create(value)!],
        },
    };
}
