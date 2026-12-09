using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Encodings.Web;
using ArquitecturaBaseMultitenant.Api.Authentication;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.Modules.Integrations.Mcp;

/// <summary>Autentica únicamente una credencial MCP. El principal no representa una cuenta humana.</summary>
internal sealed class IntegrationCredentialAuthenticationHandler(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, IIntegrationCredentialSecretReader secrets, ISecureTokenGenerator tokens,
    TimeProvider clock) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    internal static readonly object CredentialKey = new();

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!IntegrationCredentialEndpoint.IsPost(Context)) return AuthenticateResult.NoResult();
        if (Request.Headers.Authorization.Count != 1
            || !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization[0], out var header)
            || !string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
            || !IntegrationCredentialToken.TryReadPrefix(header.Parameter, out var prefix))
            return AuthenticateResult.Fail("Invalid integration credential.");

        var row = await secrets.FindByPrefixAsync(prefix, Context.RequestAborted);
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = Convert.FromHexString(tokens.Hash(header.Parameter!));
        if (row is null || !CryptographicOperations.FixedTimeEquals(hash, row.Hash)
            || row.ExpiresAtUtc <= now || row.RevokedAtUtc is not null)
            return AuthenticateResult.Fail("Invalid integration credential.");

        Context.Items[CredentialKey] = new VerifiedCredential(row, prefix);
        var claims = new[]
        {
            new Claim(TenantClaimTypes.Access, "business"),
            new Claim(TenantClaimTypes.TenantKind, "business"),
            new Claim(TenantClaimTypes.TenantId, row.TenantId.ToString("D", CultureInfo.InvariantCulture)),
            new Claim(TenantClaimTypes.IntegrationCredentialId, row.CredentialId.ToString("D", CultureInfo.InvariantCulture)),
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, IntegrationCredentialEndpoint.SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, IntegrationCredentialEndpoint.SchemeName));
    }

    internal sealed record VerifiedCredential(IntegrationCredentialSecretRow Row, string Prefix);
}
