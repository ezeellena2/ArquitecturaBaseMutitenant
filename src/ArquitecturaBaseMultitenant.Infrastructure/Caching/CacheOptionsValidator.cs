using System.Diagnostics.CodeAnalysis;
using System.Security.Authentication;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using StackExchange.Redis;

namespace ArquitecturaBaseMultitenant.Infrastructure.Caching;

/// <summary>
/// Valida la conexión a Redis al arrancar (ADR 0052 y Decisión 297). Exige una cadena válida en todos los entornos;
/// fuera de Development y Testing exige contraseña, rechaza <c>abortConnect=true</c> explícito, exige TLS fuerte salvo
/// con <see cref="CacheOptions.AllowInsecureInternalConnection"/> y rechaza protocolos TLS débiles u obsoletos.
/// </summary>
internal sealed class CacheOptionsValidator(IHostEnvironment environment) : IValidateOptions<CacheOptions>
{
    private const SslProtocols AllowedTlsProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;

    public ValidateOptionsResult Validate(string? name, CacheOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.ConnectionString))
            return ValidateOptionsResult.Fail("Cache:ConnectionString (ConnectionStrings:cache) is required.");

        if (!TryParse(options.ConnectionString, out var configuration))
            return ValidateOptionsResult.Fail("Cache:ConnectionString (ConnectionStrings:cache) is invalid.");

        if (environment.IsDevelopment() || environment.IsEnvironment("Testing"))
            return ValidateOptionsResult.Success;

        var failures = new List<string>();
        if (string.IsNullOrWhiteSpace(configuration.Password))
            failures.Add("Cache:ConnectionString (ConnectionStrings:cache) requires a password outside Development and Testing.");

        if (HasExplicitAbortConnectTrue(options.ConnectionString, configuration))
            failures.Add("Cache:ConnectionString (ConnectionStrings:cache) must not set abortConnect=true outside Development and Testing.");

        if (configuration.Ssl)
        {
            if (configuration.SslProtocols is { } protocols && (protocols & ~AllowedTlsProtocols) != 0)
                failures.Add("Cache:ConnectionString (ConnectionStrings:cache) must use None, Tls12, or Tls13.");
            if (!configuration.CheckCertificateRevocation)
                failures.Add("Cache:ConnectionString (ConnectionStrings:cache) must not disable CheckCertificateRevocation when TLS is enabled.");
        }
        else if (!options.AllowInsecureInternalConnection)
        {
            failures.Add(
                "Cache:ConnectionString (ConnectionStrings:cache) requires TLS (ssl=true) outside Development and Testing unless Cache:AllowInsecureInternalConnection is enabled.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static bool TryParse(string connectionString, [NotNullWhen(true)] out ConfigurationOptions? configuration)
    {
        // StackExchange.Redis solo entiende pares clave=valor separados por comas, no esquemas URI redis:// ni rediss://.
        var trimmed = connectionString.TrimStart();
        if (trimmed.StartsWith("redis://", StringComparison.OrdinalIgnoreCase)
            || trimmed.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
        {
            configuration = null;
            return false;
        }

        try
        {
            configuration = ConfigurationOptions.Parse(connectionString);
            return configuration.EndPoints.Count > 0;
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException or OverflowException)
        {
            configuration = null;
            return false;
        }
    }

    private static bool HasExplicitAbortConnectTrue(string connectionString, ConfigurationOptions configuration)
    {
        if (!configuration.AbortOnConnectFail) return false;
        return connectionString.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Any(IsAbortConnectTrueParameter);
    }

    private static bool IsAbortConnectTrueParameter(string segment)
    {
        var separator = segment.IndexOf('=', StringComparison.Ordinal);
        return separator > 0
            && segment[..separator].Trim().Equals("abortConnect", StringComparison.OrdinalIgnoreCase)
            && bool.TryParse(segment[(separator + 1)..].Trim(), out var abortConnect)
            && abortConnect;
    }
}
