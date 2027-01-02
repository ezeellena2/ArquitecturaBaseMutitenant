using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Services;

/// <summary>Sube, quita, recupera y muestra el logo y el ícono de la organización de la sesión.</summary>
public interface IOrganizationBrandImageService
{
    Task<Result<OrganizationBrandImageResponse>> UploadAsync(UploadOrganizationBrandImageRequest request, CancellationToken cancellationToken);

    /// <summary>Vuelve a la imagen anterior y deja la puesta en su lugar.</summary>
    Task<Result<OrganizationBrandImageResponse>> RestoreAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken);

    /// <summary>Quita la imagen puesta, que queda como anterior.</summary>
    Task<Result> RemoveAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken);

    /// <summary>Borra la imagen anterior para siempre.</summary>
    Task<Result> ForgetPreviousAsync(BrandImageKind kind, uint? version, CancellationToken cancellationToken);

    Task<Result<StoredFileResponse>> OpenAsync(BrandImageKind kind, Guid key, CancellationToken cancellationToken);
}
