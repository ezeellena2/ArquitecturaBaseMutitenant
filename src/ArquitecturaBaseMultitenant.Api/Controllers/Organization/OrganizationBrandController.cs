using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Organization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Branding;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Organization;

/// <summary>Rutas HTTP para consultar y actualizar la marca visual de la organización activa.</summary>
[ApiController]
[Route("api/organization/brand")]
[Tags("Marca de la organización")]
[Access(Access.Business)]
public sealed class OrganizationBrandController : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Settings.Read)]
    [ProducesResponseType<OrganizationBrandResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Get() => Pending();

    [HttpPut]
    [HasPermission(Permissions.Settings.Manage)]
    [ResponseVersion(nameof(UpdateOrganizationBrandResponse.Version))]
    [ProducesResponseType<UpdateOrganizationBrandResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status501NotImplemented)]
    public IActionResult Update([FromBody] UpdateOrganizationBrandHttpRequest request)
    {
        _ = request;
        return Pending();
    }

    private IActionResult Pending() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
