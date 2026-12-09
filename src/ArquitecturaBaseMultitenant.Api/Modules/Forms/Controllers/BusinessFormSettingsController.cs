using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

[ApiController]
[Route("api/organization/forms/settings")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormSettingsController : ControllerBase
{
    [HttpGet]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormOrganizationSettingsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Get() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut]
    [HasPermission(Permissions.Forms.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult Update([FromBody] UpdateFormSettingsHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
