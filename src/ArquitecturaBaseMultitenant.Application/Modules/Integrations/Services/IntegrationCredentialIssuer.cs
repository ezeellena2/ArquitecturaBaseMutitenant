using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Services;

internal sealed class IntegrationCredentialIssuer(ISecureTokenGenerator tokens)
{
    public IssuedCredentialSecret New()
    {
        var prefix = tokens.Generate()[..IntegrationCredentialSecret.PrefixLength];
        var secret = IntegrationCredentialToken.Compose(prefix, tokens.Generate());
        return new IssuedCredentialSecret(prefix, secret[^IntegrationCredentialSecret.Last4Length..],
            Convert.FromHexString(tokens.Hash(secret)), secret);
    }
}

internal sealed record IssuedCredentialSecret(string Prefix, string Last4, byte[] Hash, string Value)
{
    public override string ToString() => nameof(IssuedCredentialSecret);
}
