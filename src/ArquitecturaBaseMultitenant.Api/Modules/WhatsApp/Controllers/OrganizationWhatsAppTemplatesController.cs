using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>Plantillas que crea la organización y aprueba Meta. Una aprobada no se edita: se duplica.</summary>
[ApiController]
[Route("api/organization/whatsapp/templates")]
[Tags("WhatsApp Business management")]
[Access(Access.Business)]
[FeatureGate(WhatsAppFeature.Key)]
[HasPermission(Permissions.WhatsApp.Manage)]
public sealed class OrganizationWhatsAppTemplatesController(IWhatsAppTemplateService service) : WhatsAppTemplatesControllerBase(service)
{
    [HttpGet]
    [ProducesResponseType<WhatsAppTemplateListResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public Task<IActionResult> List([FromQuery] WhatsAppTemplateListHttpQuery query, CancellationToken cancellationToken) =>
        ListTemplatesAsync(new WhatsAppTemplateListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Status = query.Status,
        }, cancellationToken);
}

/// <summary>Plantillas de Plataforma: «Para consultas», que se crean y duplican, y las 16 «Del sistema», solo de lectura.</summary>
[ApiController]
[Route("api/platform/whatsapp/templates")]
[Tags("WhatsApp Platform management")]
[Access(Access.Platform)]
[InstalledModuleRoute(WhatsAppApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.WhatsApp.Manage)]
public sealed class PlatformWhatsAppTemplatesController(IPlatformWhatsAppTemplateService service) : WhatsAppTemplatesControllerBase(service)
{
    [HttpGet]
    [ProducesResponseType<WhatsAppTemplateListResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public Task<IActionResult> List([FromQuery] PlatformWhatsAppTemplateListHttpQuery query, CancellationToken cancellationToken) =>
        ListTemplatesAsync(new WhatsAppTemplateListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
            Sort = query.Sort,
            Status = query.Status,
            Group = query.Group,
        }, cancellationToken);
}
