using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Notifications;

[ApiController]
[Route("api/live-notices")]
[Tags("Notifications")]
[Access(Access.Consumer, Access.Business)]
public sealed class LiveNoticesController : ControllerBase
{
    internal const string MediaType = "text/event-stream";

    /// <summary>Avisos en vivo del acceso Persona o Empresa con su token de acceso.</summary>
    [HttpGet]
    [DisableRequestTimeout]
    [ProducesResponseType<string>(StatusCodes.Status200OK, MediaType)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public IActionResult Stream()
    {
        Response.Headers.CacheControl = "no-store";
        return Content(": connected\n\n", MediaType);
    }
}
