using System.Diagnostics.CodeAnalysis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

/// <summary>Controla el destino antes de poner el token de la WABA en un pedido de descarga.</summary>
internal static class WhatsAppMediaHostPolicy
{
    public static bool IsValidPattern(string? pattern)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        var domain = pattern.StartsWith("*.", StringComparison.Ordinal) ? pattern[2..] : pattern;
        return Uri.CheckHostName(domain) == UriHostNameType.Dns
            && domain.Contains('.')
            && !domain.StartsWith('.')
            && !domain.EndsWith('.')
            && !domain.Contains("..", StringComparison.Ordinal)
            && domain.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-');
    }

    public static bool TryGetAllowedUri(string? url, IReadOnlyList<string> patterns, [NotNullWhen(true)] out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            || !parsed.IsWellFormedOriginalString()
            || parsed.Scheme != Uri.UriSchemeHttps
            || parsed.HostNameType != UriHostNameType.Dns
            || !parsed.IsDefaultPort
            || parsed.UserInfo.Length > 0
            || parsed.Fragment.Length > 0
            || !patterns.Any(pattern => Matches(parsed.IdnHost, pattern)))
            return false;

        uri = parsed;
        return true;
    }

    private static bool Matches(string host, string pattern)
    {
        if (!pattern.StartsWith("*.", StringComparison.Ordinal)) return host.Equals(pattern, StringComparison.OrdinalIgnoreCase);
        var suffix = pattern.AsSpan(1);
        return host.Length > suffix.Length && host.AsSpan().EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
    }
}
