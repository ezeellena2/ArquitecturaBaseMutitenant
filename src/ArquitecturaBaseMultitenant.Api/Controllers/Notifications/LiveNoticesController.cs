using ArquitecturaBaseMultitenant.Api.Notifications;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Notifications;

[ApiController]
[Route("api/live-notices")]
[Tags("Notifications")]
[Access(Access.Consumer, Access.Business)]
public sealed class LiveNoticesController(ILiveNoticeService notices) : ControllerBase
{
    /// <summary>Avisos en vivo del acceso Persona o Empresa con su token de acceso.</summary>
    [HttpGet]
    [DisableRequestTimeout]
    [ProducesResponseType<string>(StatusCodes.Status200OK, LiveNoticeStreamResult.MediaType)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public IActionResult Stream() => new LiveNoticeStreamResult(notices);
}
