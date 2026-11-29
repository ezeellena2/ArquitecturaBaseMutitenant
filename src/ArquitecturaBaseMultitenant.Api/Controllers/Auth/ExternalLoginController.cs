using ArquitecturaBaseMultitenant.Api.Contracts.Auth;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Configuration.Auth;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using System.Security.Claims;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Google;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers.Auth;

/// <summary>
/// Inicia el desafío Google para registro, ingreso o vinculación desde Mi cuenta y procesa su callback.
/// Conserva el contexto del recorrido en el state OAuth protegido antes de delegar en los servicios.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/auth/external")]
[Tags("Auth")]
[OwnProtocol]
public sealed class ExternalLoginController(
    IExternalLoginService service,
    IAccountGoogleService accountGoogle,
    PendingDeletionCookie pendingCookie,
    IAuthenticationSchemeProvider schemes) : ControllerBase
{
    private const string CallbackPath = "/api/auth/external/callback";
    private const string SignupKey = "Signup";
    private const string AcceptedTermsKey = "AcceptedTerms";
    private const string ReturnUrlKey = "ReturnUrl";
    private const string ReturnToKey = "ReturnTo";
    private const string AccessKey = "Access";
    private const string CultureKey = "Culture";
    private const string TimeZoneKey = "TimeZoneId";
    private const string LoginProviderKey = "LoginProvider";

    [HttpGet("google")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Google([FromQuery] ExternalLoginQuery query)
    {
        return await StartGoogleChallengeAsync(query, false);
    }

    [HttpGet("google/antiforgery")]
    [ProducesResponseType<GoogleSignupAntiforgeryHttpResponse>(StatusCodes.Status200OK)]
    public IActionResult GoogleSignupAntiforgery([FromServices] IAntiforgery antiforgery)
    {
        Response.Headers.CacheControl = "no-store";
        var token = antiforgery.GetAndStoreTokens(HttpContext).RequestToken
            ?? throw new InvalidOperationException("The antiforgery request token was not created.");
        return Ok(new GoogleSignupAntiforgeryHttpResponse(token));
    }

    [HttpPost("google")]
    [Consumes("application/x-www-form-urlencoded")]
    [ValidateAntiforgeryProblem]
    [ProducesResponseType(StatusCodes.Status302Found)]
    [ProducesProblem(StatusCodes.Status400BadRequest)]
    [ProducesProblem(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GoogleSignup([FromForm] ExternalLoginQuery query) =>
        StartGoogleChallengeAsync(query, true);

    private async Task<IActionResult> StartGoogleChallengeAsync(ExternalLoginQuery query, bool signupEndpoint)
    {
        var valid = await service.ValidateStartAsync(new ExternalLoginStartRequest(query.ReturnUrl,
            query.Signup, query.AcceptedTerms, query.ReturnTo, signupEndpoint), HttpContext.RequestAborted);
        if (valid.IsFailure) return valid.ToActionResult(this);

        if (await schemes.GetSchemeAsync(GoogleDefaults.AuthenticationScheme) is null)
        {
            return NotFound();
        }

        var properties = new AuthenticationProperties { RedirectUri = CallbackPath };
        properties.Items[LoginProviderKey] = GoogleDefaults.AuthenticationScheme;
        properties.Items[SignupKey] = query.Signup ? "true" : "false";
        properties.Items[AcceptedTermsKey] = query.AcceptedTerms ? "true" : "false";
        properties.Items[ReturnUrlKey] = query.Signup ? ReturnUrls.AuthorizePath : query.ReturnUrl;
        properties.Items[ReturnToKey] = query.Signup ? query.ReturnTo : null;
        properties.Items[AccessKey] = query.Access == "business" ? "business" : "consumer";
        properties.Items[CultureKey] = query.Culture;
        properties.Items[TimeZoneKey] = query.TimeZoneId;
        return Challenge(properties, GoogleDefaults.AuthenticationScheme);
    }

    [HttpGet("callback")]
    [ProducesResponseType(StatusCodes.Status302Found)]
    public async Task<IActionResult> Callback(CancellationToken cancellationToken)
    {
        var authenticated = await HttpContext.AuthenticateAsync(IdentityConstants.ExternalScheme);
        var state = authenticated.Properties?.Items;
        if (!authenticated.Succeeded || state is null)
        {
            return RedirectWithError(ReturnUrls.LoginPath, ExternalLoginErrors.FailedCode);
        }

        if (state.ContainsKey(GoogleAccountLinkState.UserIdKey))
        {
            var accessValue = Value(state, GoogleAccountLinkState.AccessKey);
            // ADR 0060: una copia previa no guarda AccountLinkAccess y sólo iniciaba vínculos públicos.
            var scheme = accessValue is null
                ? BrowserSessionKeys.ApplicationScheme
                : GoogleAccountLinkState.TryParseAccess(accessValue, out var linkAccess)
                    ? BrowserSessionKeys.SchemeFor(linkAccess)
                    : null;
            var session = scheme is null ? null : await HttpContext.AuthenticateAsync(scheme);
            _ = Guid.TryParse(Value(state, GoogleAccountLinkState.UserIdKey), out var expectedUserId);
            _ = Guid.TryParse(session?.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var sessionUserId);
            var linked = await accountGoogle.LinkAsync(new LinkGoogleRequest(expectedUserId, sessionUserId), cancellationToken);
            return linked.IsSuccess ? LocalRedirect(ReturnUrls.AccountPath + "?google=linked")
                : RedirectWithError(ReturnUrls.AccountPath, linked.Error.Code);
        }

        var signup = Value(state, SignupKey) == "true";
        var request = new ExternalSignInRequest(Value(state, ReturnUrlKey), signup,
            Value(state, AcceptedTermsKey) == "true", Value(state, CultureKey), Value(state, TimeZoneKey),
            Value(state, AccessKey) == "business" ? Access.Business : Access.Consumer);
        var result = await service.SignInAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error.Code == AccountErrors.PendingDeletion.Code)
                pendingCookie.Write(HttpContext, result.Error);
            var signupClosed = result.Error.Code is SignupErrors.ClosedCode or SignupErrors.BusinessClosedCode;
            var destination = signup && signupClosed
                ? Value(state, AccessKey) == "business" ? ReturnUrls.BusinessSignupPath : ReturnUrls.SignupPath
                : Value(state, AccessKey) == "business" ? ReturnUrls.BusinessLoginPath : ReturnUrls.LoginPath;
            return RedirectWithError(destination, result.Error.Code,
                !signup && Value(state, ReturnUrlKey) == ReturnUrls.InvitationPath ? ReturnUrls.InvitationPath : null);
        }

        // E9: un operador vuelve al ingreso para el segundo factor; la URL no lleva identidad ni prueba, sólo el aviso
        // de consultar el desafío pendiente.
        if (result.Value.PlatformFactorPending) return LocalRedirect(ReturnUrls.LoginPath + "?factor=pending");
        if (!signup) return LocalRedirect(result.Value.ReturnUrl);
        var returnTo = Value(state, ReturnToKey);
        if (Value(state, AccessKey) == "business")
        {
            var businessReturn = ReturnUrls.IsLocalAppPath(returnTo) ? returnTo! : ReturnUrls.BusinessSignupPath;
            return LocalRedirect(businessReturn + (businessReturn.Contains('?') ? "&" : "?")
                + "google=complete");
        }
        if (!ReturnUrls.IsLocalAppPath(returnTo)) return LocalRedirect(ReturnUrls.SignupPath + "?google=complete");
        return LocalRedirect(ReturnUrls.SignupPath + QueryString.Create(
            new Dictionary<string, string?> { ["google"] = "complete", ["returnTo"] = returnTo }));
    }

    private LocalRedirectResult RedirectWithError(string path, string code, string? returnUrl = null)
    {
        var parameters = new Dictionary<string, string?> { ["error"] = code };
        if (returnUrl is not null) parameters["returnUrl"] = returnUrl;
        return LocalRedirect(path + QueryString.Create(parameters));
    }

    private static string? Value(IDictionary<string, string?> state, string key) =>
        state.TryGetValue(key, out var value) ? value : null;

}
