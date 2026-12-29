using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Organization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Organization;

/// <summary>Rutas HTTP para consultar y actualizar la marca visual de la organización activa.</summary>
[ApiController]
[Route("api/organization/brand")]
[Tags("Marca de la organización")]
[Access(Access.Business)]
public sealed class OrganizationBrandController(IOrganizationBrandService service) : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Settings.Read)]
    [ProducesResponseType<OrganizationBrandResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        (await service.GetAsync(cancellationToken)).ToActionResult(this);

    [HttpPut]
    [HasPermission(Permissions.Settings.Manage)]
    [ResponseVersion(nameof(UpdateOrganizationBrandResponse.Version))]
    [ProducesResponseType<UpdateOrganizationBrandResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update([FromBody] UpdateOrganizationBrandHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.UpdateAsync(request.ToModel(), cancellationToken)).ToActionResult(this);
}
