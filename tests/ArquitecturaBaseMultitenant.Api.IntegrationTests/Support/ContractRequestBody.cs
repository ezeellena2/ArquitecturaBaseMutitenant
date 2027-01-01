using Microsoft.AspNetCore.Http.Metadata;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>Ofrece el tipo de contenido de la ruta para que las matrices lleguen al control de acceso, incluso en subidas.</summary>
internal static class ContractRequestBody
{
    private const string OctetStream = "application/octet-stream";

    internal static HttpContent? EmptyUpload(IAcceptsMetadata? accepts)
    {
        if (accepts is null) return null;
        if (accepts.ContentTypes.Contains(OctetStream, StringComparer.OrdinalIgnoreCase)) return Binary([]);
        return accepts.ContentTypes.Any(type => type.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase))
            ? new MultipartFormDataContent() : null;
    }

    internal static ByteArrayContent Binary(byte[] bytes) => new(bytes) { Headers = { ContentType = new(OctetStream) } };
}
