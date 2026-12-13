using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Models.StructuredData;

public static class StructuredAuthoringExampleMedia
{
    public static bool Supports(string mediaType) => mediaType is FileMediaTypes.Jpeg or FileMediaTypes.Png or FileMediaTypes.Pdf
        or FileMediaTypes.WordOpenXml;
}
