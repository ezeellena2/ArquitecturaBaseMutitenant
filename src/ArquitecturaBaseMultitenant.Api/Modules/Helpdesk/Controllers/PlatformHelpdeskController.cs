using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Bandeja de Plataforma para operadores con permiso individual.</summary>
[ApiController]
[Route("api/platform/helpdesk/requests")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Platform)]
[InstalledModuleRoute(HelpdeskApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Helpdesk.Read)]
public sealed class PlatformHelpdeskController(IPlatformHelpdeskService service, IPlatformHelpdeskDetailService details) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PlatformHelpdeskPageResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] PlatformHelpdeskRequestsHttpQuery query, CancellationToken ct) =>
        (await service.ListAsync(new PlatformHelpdeskQuery(query.Search, query.Type, query.Status?.ToString(),
            query.CreatedFromUtc, query.CreatedToUtc, query.After, query.Limit, query.OrganizationId,
            query.DeliveryState, query.Sort), ct)).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<PlatformHelpdeskRequestDetailResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await details.GetAsync(id, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/captures/{fileId:guid}")]
    [ProducesResponseType<byte[]>(200, "image/jpeg", "image/png")]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Capture([FromRoute] Guid id, [FromRoute] Guid fileId,
        [FromQuery] StoredFileVariant? variant, CancellationToken ct) =>
        (await details.CaptureAsync(id, fileId, variant ?? StoredFileVariant.Content, ct)).ToFileResult(this);
}
