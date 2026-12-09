using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.Integrations;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;

/// <summary>Un secreto de integración tiene prefijo público y un sufijo de 256 bits que no se vuelve a mostrar.</summary>
public static class IntegrationCredentialToken
{
    private const string Marker = "abmi_";
    private const char Separator = '_';
    private const int SeparatorIndex = IntegrationCredentialSecret.PrefixLength + 5;
    private const int SuffixStart = SeparatorIndex + 1;

    public static string Compose(string prefix, string suffix) => string.Concat(Marker, prefix, Separator, suffix);

    public static bool TryReadPrefix(string? secret, out string prefix)
    {
        prefix = string.Empty;
        if (secret is not { Length: SuffixStart + ISecureTokenGenerator.TokenLength }
            || !secret.StartsWith(Marker, StringComparison.Ordinal)
            || secret[SeparatorIndex] != Separator
            || !ISecureTokenGenerator.HasTokenFormat(secret[SuffixStart..]))
            return false;

        var candidate = secret[Marker.Length..SeparatorIndex];
        if (!candidate.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_')) return false;
        prefix = candidate;
        return true;
    }
}
