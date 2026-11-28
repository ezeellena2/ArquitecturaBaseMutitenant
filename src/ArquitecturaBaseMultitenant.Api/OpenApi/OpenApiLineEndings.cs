using Microsoft.OpenApi;

namespace ArquitecturaBaseMultitenant.Api.OpenApi;

/// <summary>
/// Los textos del contrato salen de los comentarios XML con el salto de renglón del archivo fuente: <c>\r\n</c> en una copia de
/// Windows y <c>\n</c> en Linux. Quedan todos en <c>\n</c>, así <c>docs/contracts/openapi.json</c> sale igual en los dos sistemas
/// y el CI lo puede comparar con el commiteado (KAN-164).
/// </summary>
internal static class OpenApiLineEndings
{
    public static void Normalize(OpenApiDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var operations = (document.Paths?.Values ?? Enumerable.Empty<IOpenApiPathItem>()).OfType<OpenApiPathItem>()
            .SelectMany(item => item.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>());
        foreach (var operation in operations)
        {
            operation.Summary = Lf(operation.Summary);
            operation.Description = Lf(operation.Description);
            foreach (var parameter in (operation.Parameters ?? Enumerable.Empty<IOpenApiParameter>()).OfType<OpenApiParameter>())
                parameter.Description = Lf(parameter.Description);
            if (operation.RequestBody is OpenApiRequestBody body) body.Description = Lf(body.Description);
            foreach (var response in (operation.Responses?.Values ?? Enumerable.Empty<IOpenApiResponse>()).OfType<OpenApiResponse>())
                response.Description = Lf(response.Description);
        }

        var visited = new HashSet<OpenApiSchema>(ReferenceEqualityComparer.Instance);
        foreach (var schema in document.Components?.Schemas?.Values ?? Enumerable.Empty<IOpenApiSchema>()) Visit(schema, visited);
    }

    private static void Visit(IOpenApiSchema? schema, HashSet<OpenApiSchema> visited)
    {
        if (schema is not OpenApiSchema concrete || !visited.Add(concrete)) return;
        concrete.Description = Lf(concrete.Description);
        foreach (var property in concrete.Properties?.Values ?? Enumerable.Empty<IOpenApiSchema>()) Visit(property, visited);
        Visit(concrete.Items, visited);
        Visit(concrete.AdditionalProperties, visited);
        foreach (var part in (concrete.AllOf ?? []).Concat(concrete.AnyOf ?? []).Concat(concrete.OneOf ?? [])) Visit(part, visited);
    }

    private static string? Lf(string? text) => text?.Replace("\r\n", "\n", StringComparison.Ordinal);
}
