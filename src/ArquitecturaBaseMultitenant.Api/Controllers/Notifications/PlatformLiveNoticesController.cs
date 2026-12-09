using ArquitecturaBaseMultitenant.Api.Notifications;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Notifications;

[ApiController]
[Route("api/platform/live-notices")]
[Tags("Notifications")]
[Access(Access.Platform)]
public sealed class PlatformLiveNoticesController(ILiveNoticeService notices) : ControllerBase
{
    /// <summary>Avisos en vivo con la cookie vigente de la sesión de Plataforma.</summary>
    [HttpGet]
    [DisableRequestTimeout]
    [PlatformLiveNoticeSession]
    [ProducesResponseType<string>(StatusCodes.Status200OK, LiveNoticeStreamResult.MediaType)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public IActionResult Stream() => new LiveNoticeStreamResult(notices);
}
