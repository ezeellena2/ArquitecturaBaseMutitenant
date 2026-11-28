using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Auth;

/// <summary>Inicia y verifica el ingreso por código de correo; el servicio decide qué identidad puede acceder.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth/login-code")]
[Tags("Auth")]
public sealed class LoginCodeController(ILoginCodeService service) : ControllerBase
{
    [HttpPost]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginCode)]
    [ProducesResponseType<RequestLoginCodeResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> RequestLoginCode([FromBody] RequestLoginCodeHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.RequestLoginCodeAsync(new RequestLoginCodeRequest(request.Email,
            request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number),
            request.Channel), cancellationToken)).ToAcceptedResult(this);

    [HttpPost("verify")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginVerify)]
    [ProducesResponseType<VerifyLoginCodeResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> VerifyLoginCode([FromBody] VerifyLoginCodeHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.VerifyLoginCodeAsync(new VerifyLoginCodeRequest(request.Email, request.Code, request.ReturnUrl,
            request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number),
            request.Channel, request.Access), cancellationToken)).ToActionResult(this);
}
