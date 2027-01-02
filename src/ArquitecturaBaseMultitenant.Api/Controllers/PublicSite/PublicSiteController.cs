using ArquitecturaBaseMultitenant.Api.Contracts.PublicSite;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.PublicSite;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace ArquitecturaBaseMultitenant.Api.Controllers.PublicSite;

/// <summary>Rutas sin sesión de la página, el logo y el ícono de la organización de cada subdominio publicado.</summary>
[ApiController]
[Route("api/public-site")]
[Tags("Sitio público")]
[PublicSite]
[AllowAnonymous]
public sealed class PublicSiteController(IPublicSiteService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PublicSiteHttpResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        (await service.GetAsync(cancellationToken)).ToActionResult(this, PublicSiteHttpResponse.FromModel);

    [HttpGet("logo")]
    [ProducesResponseType<byte[]>(StatusCodes.Status200OK, "image/png", "image/jpeg", "image/webp")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetLogo(CancellationToken cancellationToken) =>
        Image(await service.GetLogoAsync(cancellationToken));

    [HttpGet("icon")]
    [ProducesResponseType<byte[]>(StatusCodes.Status200OK, "image/png")]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetIcon(CancellationToken cancellationToken) =>
        Image(await service.GetIconAsync(cancellationToken));

    private IActionResult Image(Result<PublicSiteLogoResponse> result)
    {
        if (result.IsFailure) return result.ToActionResult(this);

        Response.Headers.CacheControl = "public, max-age=0, must-revalidate";
        var logo = result.Value;
        return new FileContentResult(logo.Bytes, logo.ContentType)
        {
            EntityTag = new EntityTagHeaderValue("\"public-page-" + logo.Tag + "\""),
        };
    }
}
