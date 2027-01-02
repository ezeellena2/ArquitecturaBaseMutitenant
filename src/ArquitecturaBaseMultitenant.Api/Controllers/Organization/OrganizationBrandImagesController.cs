using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Organization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Branding;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Organization;

/// <summary>Rutas HTTP del logo y el ícono de la organización activa. Cada imagen tiene su versión.</summary>
[ApiController]
[Route("api/organization/brand/images/{kind}")]
[Tags("Marca de la organización")]
[Access(Access.Business)]
public sealed class OrganizationBrandImagesController(IOrganizationBrandImageService service) : ControllerBase
{
    /// <summary>La puesta la ve cualquier miembro. El servicio pide además «Ver la configuración» para la anterior.</summary>
    [HttpGet("{key:guid}")]
    [ProducesResponseType<byte[]>(StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get([FromRoute] BrandImageKind kind, [FromRoute] Guid key, CancellationToken cancellationToken) =>
        (await service.OpenAsync(kind, key, cancellationToken)).ToRevalidatedImageResult(this, key);

    [HttpPut]
    [HasPermission(Permissions.Settings.Manage)]
    [Consumes("multipart/form-data")]
    [BrandUploadSlot]
    [RequestSizeLimit(BrandUploadSlotAttribute.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = BrandUploadSlotAttribute.MaxMultipartBytes)]
    [ResponseVersion(nameof(OrganizationBrandImageResponse.Version))]
    [ProducesResponseType<OrganizationBrandImageResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status413PayloadTooLarge)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Upload([FromRoute] BrandImageKind kind, [FromForm] UploadBrandImageHttpRequest request,
        CancellationToken cancellationToken)
    {
        await using var content = request.File?.OpenReadStream();
        return (await service.UploadAsync(new UploadOrganizationBrandImageRequest(kind, content, request.Version), cancellationToken))
            .ToActionResult(this);
    }

    [HttpDelete]
    [HasPermission(Permissions.Settings.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Remove([FromRoute] BrandImageKind kind, [FromQuery] uint? version, CancellationToken cancellationToken) =>
        (await service.RemoveAsync(kind, version, cancellationToken)).ToActionResult(this);

    [HttpPost("previous")]
    [HasPermission(Permissions.Settings.Manage)]
    [ResponseVersion(nameof(OrganizationBrandImageResponse.Version))]
    [ProducesResponseType<OrganizationBrandImageResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Restore([FromRoute] BrandImageKind kind, [FromBody] RestoreBrandImageHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.RestoreAsync(kind, request.Version, cancellationToken)).ToActionResult(this);

    [HttpDelete("previous")]
    [HasPermission(Permissions.Settings.Manage)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ForgetPrevious([FromRoute] BrandImageKind kind, [FromQuery] uint? version,
        CancellationToken cancellationToken) =>
        (await service.ForgetPreviousAsync(kind, version, cancellationToken)).ToActionResult(this);
}
