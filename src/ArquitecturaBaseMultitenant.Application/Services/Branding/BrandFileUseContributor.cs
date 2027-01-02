using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Services.Branding;

/// <summary>Un solo uso de archivos para las imágenes de Marca. Cada destino exige su propia limpieza.</summary>
internal sealed class BrandFileUseContributor(IOrganizationBrandReader brands, ICurrentUser user, IPermissionService permissions)
    : IFileUseContributor, IStoredFileReadPolicy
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

    public IReadOnlyList<FileUseDefinition> Uses => [Definition with { ReadPolicy = this }];
    public Error NotFound => BrandErrors.ImageNotFound;
    public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.Inline;

    /// <summary>La puesta la ve cualquier miembro. La anterior, quien puede ver Marca.</summary>
    public async Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
    {
        if (user.Access != Access.Business || user.UserId is not { } viewer) return false;
        var image = (await brands.ListImagesAsync(ct)).SingleOrDefault(row => row.Id == target.ResourceId);
        return image?.Current?.Key == target.FileId
            || image?.Previous?.Key == target.FileId && await permissions.HasPermissionAsync(viewer, Permissions.Settings.Read, ct);
    }
}
