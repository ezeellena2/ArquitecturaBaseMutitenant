using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace ArquitecturaBaseMultitenant.Infrastructure.Http;

/// <summary>Perfiles explícitos de transporte saliente hacia proveedores externos (<c>ADR 0077 §4</c>, <c>KAN-458</c>).</summary>
public enum ExternalHttpProfile
{
    /// <summary>API de un proveedor externo (Meta, Anthropic): sin redirecciones, sin loggers HTTP y sin CircuitBreaker global.</summary>
    ProviderApi,

    /// <summary>Descarga o verificación de activos/medios externos: sin redirecciones, sin loggers HTTP y sin reintentos automáticos.</summary>
    ExternalMediaNoRedirect,

    /// <summary>Consulta pública de solo lectura (DNS-over-HTTPS): resiliencia solo en métodos seguros y sin CircuitBreaker compartido.</summary>
    PublicLookup,
}

/// <summary>
/// Único punto de registro de <see cref="HttpClient"/> hacia proveedores externos (<c>ADR 0077 §4</c>, <c>KAN-458</c>).
/// Siempre quita loggers HTTP crudos, desactiva redirecciones automáticas, acota la vida de conexiones en el pool y evita
/// cualquier <c>CircuitBreaker</c> compartido en memoria entre organizaciones.
/// </summary>
public static class ExternalHttpClientExtensions
{
    public static readonly TimeSpan PooledConnectionLifetime = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan DefaultPublicLookupTimeout = TimeSpan.FromSeconds(10);

    public static IHttpClientBuilder AddExternalHttpClient(
        this IServiceCollection services,
        string name,
        ExternalHttpProfile profile,
        Action<HttpClient>? configureClient = null,
        TimeSpan? resilienceTimeout = null,
        TimeSpan? connectTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var builder = configureClient is null
            ? services.AddHttpClient(name)
            : services.AddHttpClient(name, configureClient);

        return ApplyProfile(builder, profile, resilienceTimeout, connectTimeout);
    }

    public static IHttpClientBuilder AddExternalHttpClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClient>(
        this IServiceCollection services,
        ExternalHttpProfile profile,
        Action<HttpClient>? configureClient = null,
        TimeSpan? resilienceTimeout = null,
        TimeSpan? connectTimeout = null)
        where TClient : class
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = configureClient is null
            ? services.AddHttpClient<TClient>()
            : services.AddHttpClient<TClient>(configureClient);

        return ApplyProfile(builder, profile, resilienceTimeout, connectTimeout);
    }

    public static IHttpClientBuilder AddExternalHttpClient<TClient, [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>(
        this IServiceCollection services,
        ExternalHttpProfile profile,
        Action<HttpClient>? configureClient = null,
        TimeSpan? resilienceTimeout = null,
        TimeSpan? connectTimeout = null)
        where TClient : class
        where TImplementation : class, TClient
    {
        ArgumentNullException.ThrowIfNull(services);

        var builder = configureClient is null
            ? services.AddHttpClient<TClient, TImplementation>()
            : services.AddHttpClient<TClient, TImplementation>(configureClient);

        return ApplyProfile(builder, profile, resilienceTimeout, connectTimeout);
    }

    private static IHttpClientBuilder ApplyProfile(
        IHttpClientBuilder builder,
        ExternalHttpProfile profile,
        TimeSpan? resilienceTimeout,
        TimeSpan? connectTimeout)
    {
        if (!Enum.IsDefined(profile))
        {
            throw new ArgumentOutOfRangeException(nameof(profile), profile, "Unknown external HTTP profile.");
        }

        if (resilienceTimeout is { } explicitTimeout && explicitTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(resilienceTimeout), "Resilience timeout must be positive.");
        }

        if (connectTimeout is { } explicitConnect && explicitConnect <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(connectTimeout), "Connect timeout must be positive.");
        }

        if (profile == ExternalHttpProfile.ExternalMediaNoRedirect && resilienceTimeout is not null)
        {
            throw new ArgumentException("ExternalMediaNoRedirect does not use automatic resilience retries.", nameof(resilienceTimeout));
        }

        builder.ConfigurePrimaryHttpMessageHandler(() => CreateSocketsHandler(connectTimeout));
        builder.RemoveAllLoggers();
#pragma warning disable EXTEXP0001
        builder.RemoveAllResilienceHandlers();
#pragma warning restore EXTEXP0001

        var effectiveResilienceTimeout = profile switch
        {
            ExternalHttpProfile.PublicLookup => resilienceTimeout ?? DefaultPublicLookupTimeout,
            ExternalHttpProfile.ProviderApi => resilienceTimeout,
            _ => null,
        };

        if (effectiveResilienceTimeout is { } timeout)
        {
            builder.AddStandardResilienceHandler(resilience => ConfigureMultiTenantResilience(resilience, timeout));
        }

        return builder;
    }

    internal static SocketsHttpHandler CreateSocketsHandler(TimeSpan? connectTimeout = null)
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = PooledConnectionLifetime,
        };
        if (connectTimeout is { } connect)
        {
            handler.ConnectTimeout = connect;
        }

        return handler;
    }

    internal static void ConfigureMultiTenantResilience(HttpStandardResilienceOptions resilience, TimeSpan timeout)
    {
        resilience.Retry.DisableForUnsafeHttpMethods();
        resilience.AttemptTimeout.Timeout = timeout;
        resilience.TotalRequestTimeout.Timeout = timeout;
        // Las opciones exigen un muestreo del circuito de al menos el doble de la espera por intento.
        // El circuito por proceso queda siempre apagado para que una organización mal configurada no bloquee a las demás.
        resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromTicks(timeout.Ticks * 2);
        resilience.CircuitBreaker.ShouldHandle = static _ => ValueTask.FromResult(false);
    }
}
