using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ArquitecturaBaseMultitenant.Domain.Settings;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Auth;

/// <summary>
/// «Recuperar mi cuenta», sin sesión. Valida la cuenta anterior y el nuevo destino sin entregar una sesión;
/// los límites por IP son los del ingreso por código.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/account-recovery")]
[Tags("Auth")]
public sealed class AccountRecoveryController(IAccountRecoveryService service) : ControllerBase
{
    [HttpPost("preview")]
    [RateLimit(RateLimitProfile.LoginCode)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Preview([FromBody] PreviewAccountRecoveryHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.PreviewAsync(new PreviewAccountRecoveryRequest(request.PreviousEmail,
            request.PreviousPhone is { } phone ? new PhoneInputRequest(phone.Country, phone.Number) : null),
            cancellationToken)).ToActionResult(this);

    [HttpPost("code")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginCode)]
    [ProducesResponseType<RequestLoginCodeResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RequestCode([FromBody] RequestRecoveryCodeHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.RequestCodeAsync(new RequestRecoveryCodeRequest(request.Email, request.Nonce,
            request.Phone is { } phone ? new PhoneInputRequest(phone.Country, phone.Number) : null, request.Channel),
            cancellationToken)).ToAcceptedResult(this);

    [HttpPost("verify")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginVerify)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> VerifyCode([FromBody] VerifyRecoveryCodeHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.VerifyCodeAsync(new VerifyRecoveryCodeRequest(request.Email, request.Nonce, request.Code,
            request.Phone is { } phone ? new PhoneInputRequest(phone.Country, phone.Number) : null, request.Channel),
            cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginVerify)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Submit([FromBody] SubmitAccountRecoveryHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.SubmitAsync(new SubmitAccountRecoveryRequest(request.Email, request.Nonce, request.PreviousEmail,
            request.PreviousPhone is { } previous ? new PhoneInputRequest(previous.Country, previous.Number) : null,
            request.Phone is { } phone ? new PhoneInputRequest(phone.Country, phone.Number) : null, request.Channel),
            cancellationToken)).ToAcceptedResult(this);
}
