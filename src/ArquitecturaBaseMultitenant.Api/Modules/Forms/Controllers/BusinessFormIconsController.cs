using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

/// <summary>Edición del emoji de un recurso de la organización con su permiso de gestión y su versión.</summary>
[ApiController]
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormIconsController(IFormIconService icons) : ControllerBase
{
    [HttpPut("{id:guid}/icon")]
    [HasPermission(Permissions.Forms.Manage)]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormIconResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ChangeForm([FromRoute] Guid id, [FromBody] ChangeFormIconHttpRequest request, CancellationToken ct) =>
        (await icons.ChangeFormAsync(new ChangeFormIconRequest(id, request.Icon, request.ExpectedIcon, request.Version), ct))
            .ToActionResult(this);

    [HttpPut("catalogs/{id:guid}/icon")]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [ResponseVersion("Version")]
    [ProducesResponseType<FormIconResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ChangeCatalog([FromRoute] Guid id, [FromBody] ChangeFormIconHttpRequest request, CancellationToken ct) =>
        (await icons.ChangeCatalogAsync(new ChangeFormIconRequest(id, request.Icon, request.ExpectedIcon, request.Version), ct))
            .ToActionResult(this);
}
