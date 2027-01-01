using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Un solo uso de archivos para las imágenes de Marca. Cada destino exige su propia limpieza.</summary>
internal sealed class BrandFileUseContributor : IFileUseContributor
{
    internal const string Use = "brand:image";
    internal const string Logo = "logo";
    internal const string Icon = "icon";
    internal const long MaxUploadBytes = 1024 * 1024;
    private const int MaxSide = 4000;
    private const long MaxStoredBytes = 512 * 1024;
    private static readonly FileUseDefinition Definition = new(Use,
        new[] { FileMediaTypes.Png, FileMediaTypes.Jpeg, FileMediaTypes.Webp }
            .ToFrozenDictionary(type => type, _ => (long?)MaxUploadBytes, StringComparer.Ordinal),
        CreateImageThumbnail: false)
    {
        ImageVariants = new Dictionary<string, ImageSanitization>(StringComparer.Ordinal)
        {
            [Logo] = new(800, 400)
            {
                MaxInputSide = MaxSide,
                MaxOutputBytes = MaxStoredBytes,
                MeasureLuminance = true,
            },
            [Icon] = new(256, 256)
            {
                MaxInputSide = MaxSide,
                MaxOutputBytes = MaxStoredBytes,
                MinSquareSide = 64,
                RequirePng = true,
                MeasureLuminance = true,
            },
        }.ToFrozenDictionary(StringComparer.Ordinal),
    };

    public IReadOnlyList<FileUseDefinition> Uses => [Definition];
}
