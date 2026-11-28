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

/// <summary>Expone el alta personal por correo en dos pasos; la creación de cuenta y espacio queda en Application.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth/signup")]
[Tags("Auth")]
public sealed class SignupController(IAccountService service) : ControllerBase
{
    [HttpPost]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginCode)]
    [ProducesResponseType<RequestLoginCodeResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RequestCode([FromBody] SignupHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.RequestSignupCodeAsync(new SignupRequest(request.Email, request.AcceptedTerms,
            request.Culture, request.TimeZoneId, request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number), request.Channel), cancellationToken)).ToAcceptedResult(this);

    [HttpPost("verify")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginVerify)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Verify([FromBody] VerifySignupHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.VerifySignupAsync(new VerifySignupRequest(request.Email, request.Code,
            request.AcceptedTerms, request.Culture, request.TimeZoneId, request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number), request.Channel), cancellationToken)).ToActionResult(this);
}
