using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// Cantidad de consultas en Plataforma sin tomar, separada del listado para el distintivo del menú sin arrastrar diez filas.
/// </summary>
[ApiController]
[Route("api/platform/whatsapp/untaken")]
[Tags("WhatsApp Platform inquiries")]
[Access(Access.Platform)]
[InstalledModuleRoute(WhatsAppApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.WhatsApp.Attend)]
public sealed class PlatformWhatsAppUntakenController(IPlatformWhatsAppUntakenService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<WhatsAppPlatformUntakenResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        (await service.GetUntakenAsync(cancellationToken)).ToActionResult(this);
}
