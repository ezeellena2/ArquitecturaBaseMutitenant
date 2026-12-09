using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Notifications;

[ApiController]
[Route("api/platform/live-notices")]
[Tags("Notifications")]
[Access(Access.Platform)]
public sealed class PlatformLiveNoticesController : ControllerBase
{
    /// <summary>Avisos en vivo con la cookie vigente de la sesión de Plataforma.</summary>
    [HttpGet]
    [DisableRequestTimeout]
    [PlatformLiveNoticeSession]
    [ProducesResponseType<string>(StatusCodes.Status200OK, LiveNoticesController.MediaType)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public IActionResult Stream()
    {
        Response.Headers.CacheControl = "no-store";
        return Content(": connected\n\n", LiveNoticesController.MediaType);
    }
}
