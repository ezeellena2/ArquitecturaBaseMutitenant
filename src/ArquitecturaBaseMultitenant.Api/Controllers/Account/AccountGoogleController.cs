using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Account;

/// <summary>Inicia el desafío de Google para vincularlo a la cuenta actual; la vinculación ocurre tras el callback validado.</summary>
[ApiController]
[Route("api/me/external/google")]
[Access(Access.Consumer, Access.Business, Access.Platform)]
[OwnProtocol]
[Tags("Account")]
public sealed class AccountGoogleController(IAccountGoogleService service, IAuthenticationSchemeProvider schemes) : ControllerBase
{
    [HttpPost]
    [Consumes("application/json")]
    [ValidateAntiforgeryProblem]
    [ProducesResponseType<GoogleChallengeResponse>(StatusCodes.Status200OK)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status403Forbidden)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> LinkGoogle(CancellationToken cancellationToken)
    {
        var identity = await service.GetLinkContextAsync(cancellationToken);
        if (identity.IsFailure) return identity.ToActionResult(this);
        if (await schemes.GetSchemeAsync(GoogleDefaults.AuthenticationScheme) is null) return NotFound();
        var properties = new AuthenticationProperties { RedirectUri = GoogleAccountLinkState.CallbackPath };
        properties.Items["LoginProvider"] = GoogleDefaults.AuthenticationScheme;
        properties.Items[GoogleAccountLinkState.UserIdKey] = identity.Value.UserId.ToString("D");
        properties.Items[GoogleAccountLinkState.AccessKey] = GoogleAccountLinkState.FormatAccess(identity.Value.Access);
        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }
}
