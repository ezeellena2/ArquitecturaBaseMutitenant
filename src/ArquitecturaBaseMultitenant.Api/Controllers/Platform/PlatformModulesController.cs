using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Contracts.Platform;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Platform;

/// <summary>Oferta y decisiones de Plataforma sobre los pedidos de módulos.</summary>
[ApiController]
[Route("api/platform/modules")]
[Tags("Módulos de Plataforma")]
[Access(Access.Platform)]
public sealed class PlatformModulesController(IPlatformModuleService service, IPlatformModuleRequestService requests,
    IPlatformModuleRequestDecisionService decisions, IModulePriceService prices) : ControllerBase
{
    [HttpGet]
    [HasPlatformPermission(PlatformPermissions.Modules.Read)]
    [ProducesResponseType<IReadOnlyList<PlatformModuleResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(CancellationToken ct) =>
        (await service.ListAsync(ct)).ToActionResult(this);

    [HttpPut("{key}")]
    [HasPlatformPermission(PlatformPermissions.Modules.Manage)]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(string key, [FromBody] UpdateModuleOfferHttpRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(key, request.ToModel(), ct)).ToActionResult(this);

    [HttpGet("{key}")]
    [HasPlatformPermission(PlatformPermissions.Modules.Read)]
    [ProducesResponseType<PlatformModuleDetailResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(string key, [FromQuery] ModulePricesQuery query, CancellationToken ct) =>
        (await prices.GetAsync(key, query.ToModel(), ct)).ToActionResult(this);

    [HttpPost("{key}/prices")]
    [HasPlatformPermission(PlatformPermissions.Modules.Manage)]
    [Idempotent]
    [ProducesResponseType<ModulePricePublishedResponse>(StatusCodes.Status201Created)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> PublishPrice(string key, [FromBody] PublishModulePriceHttpRequest request, CancellationToken ct)
    {
        var result = await prices.PublishAsync(key, request.ToModel(), ct);
        return result.IsSuccess ? CreatedAtAction(nameof(Get), new { key, priceId = result.Value.Id }, result.Value) : result.ToActionResult(this);
    }

    [HttpGet("requests/paged")]
    [HasPlatformPermission(PlatformPermissions.Modules.Read)]
    [ProducesResponseType<PagedResult<PlatformModuleRequestResponse>>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ListRequests([FromQuery] ModuleRequestsQuery query, CancellationToken ct) =>
        (await requests.ListRequestsAsync(query.ToModel(), ct)).ToActionResult(this);

    [HttpGet("requests/filter-counts")]
    [HasPlatformPermission(PlatformPermissions.Modules.Read)]
    [ProducesResponseType<ModuleRequestFilterCounts>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> CountRequests([FromQuery] ModuleRequestsQuery query, CancellationToken ct) =>
        (await requests.CountRequestsAsync(query.ToModel(), ct)).ToActionResult(this);

    [HttpPost("requests/{id:guid}/approve")]
    [HasPlatformPermission(PlatformPermissions.Modules.Manage)]
    [Idempotent]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Approve(Guid id, [FromBody] ApproveModuleHttpRequest request, CancellationToken ct) =>
        (await decisions.ApproveAsync(id, request.ToModel(), ct)).ToActionResult(this);

    [HttpPost("requests/{id:guid}/reject")]
    [HasPlatformPermission(PlatformPermissions.Modules.Manage)]
    [Idempotent]
    [ProducesResponseType<VersionResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Reject(Guid id, [FromBody] RejectModuleHttpRequest request, CancellationToken ct) =>
        (await decisions.RejectAsync(id, request.ToModel(), ct)).ToActionResult(this);
}
