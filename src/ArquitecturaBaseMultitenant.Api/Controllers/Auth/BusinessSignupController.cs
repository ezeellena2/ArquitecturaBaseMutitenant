using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using ArquitecturaBaseMultitenant.Domain.Settings;
using System.Security.Claims;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Auth;

/// <summary>Verifica por correo la identidad empresarial antes de crear su organización.</summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth/business-signup")]
[Tags("Auth")]
public sealed class BusinessSignupController(IBusinessSignupService service) : ControllerBase
{
    [HttpPost("code")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginCode)]
    [ProducesResponseType<RequestLoginCodeResponse>(StatusCodes.Status202Accepted)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RequestCode([FromBody] SignupHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.RequestEmailCodeAsync(new SignupRequest(request.Email, request.AcceptedTerms,
            request.Culture, request.TimeZoneId, request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number), request.Channel), cancellationToken)).ToAcceptedResult(this);

    [HttpPost("verify")]
    [Idempotent]
    [RateLimit(RateLimitProfile.LoginVerify)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Verify([FromBody] VerifySignupHttpRequest request,
        CancellationToken cancellationToken) =>
        (await service.VerifyEmailCodeAsync(new VerifySignupRequest(request.Email, request.Code,
            request.AcceptedTerms, request.Culture, request.TimeZoneId, request.Phone is null ? null : new PhoneInputRequest(request.Phone.Country, request.Phone.Number), request.Channel), cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Consumes("application/json")]
    [Idempotent]
    [ValidateAntiforgeryProblem(NoStore = true)]
    [ProducesResponseType<BusinessSignupResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status401Unauthorized)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status409Conflict)]
    [ProducesProblem(StatusCodes.Status422UnprocessableEntity)]
    public async Task<IActionResult> Create([FromBody] BusinessSignupHttpRequest request,
        CancellationToken cancellationToken)
    {
        var applicationSession = await HttpContext.AuthenticateAsync(IdentityConstants.ApplicationScheme);
        if (!applicationSession.Succeeded
            || !Guid.TryParse(applicationSession.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            || userId == Guid.Empty)
            return Result.Failure(BusinessSignupErrors.IdentityRequired).ToActionResult(this);

        var businessSignup = new BusinessSignupRequest(request.OrganizationName, request.Slug,
            request.FirstCompanyName, request.TaxId is null ? null
                : new BusinessSignupTaxId(request.TaxId.Type, request.TaxId.Number), request.AcceptedTerms);
        return (await service.CreateOrganizationAsync(userId, this.GetIdempotencyKey(), businessSignup, cancellationToken))
            .ToActionResult(this);
    }
}
