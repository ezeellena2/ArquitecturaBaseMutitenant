using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>
/// Valida las opciones de caché Redis al arrancar (Decisión 297, ADR 0052): cadena válida en todos los entornos; fuera
/// de Development y Testing exige contraseña, rechaza <c>abortConnect=true</c> explícito, exige TLS fuerte salvo con
/// <c>Cache:AllowInsecureInternalConnection=true</c> y rechaza protocolos débiles.
/// </summary>
public sealed class CacheOptionsValidatorTests
{
    [Theory]
    [InlineData("Development", "")]
    [InlineData("Testing", "   ")]
    [InlineData("Production", "")]
    [InlineData("Production", "ssl=true")]
    [InlineData("Production", "localhost:6379,unknownOption=1")]
    [InlineData("Production", "localhost:999999,password=secret,ssl=true")]
    [InlineData("Production", "rediss://:secret@redis.example.test:6380")]
    [InlineData("Development", "redis://localhost:6379")]
    public void Empty_or_unparseable_connection_string_is_rejected_in_every_environment(
        string environmentName, string connectionString)
    {
        var result = Validate(environmentName, new CacheOptions
        {
            Environment = environmentName,
            ConnectionString = connectionString,
        });

        Assert.True(result.Failed);
        Assert.Contains("Cache:ConnectionString", result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("unknownOption", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Development", "localhost:6379")]
    [InlineData("Development", "localhost:6379,abortConnect=true")]
    [InlineData("Testing", "127.0.0.1:6379")]
    public void Development_and_testing_accept_local_redis_without_tls_or_password(
        string environmentName, string connectionString)
    {
        var result = Validate(environmentName, new CacheOptions
        {
            Environment = environmentName,
            ConnectionString = connectionString,
        });

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Theory]
    [InlineData("Production", "redis.internal:6379,ssl=true")]
    [InlineData("Staging", "redis.internal:6380,ssl=true")]
    [InlineData("Production", "redis.internal:6379")]
    public void Non_development_without_password_is_rejected(string environmentName, string connectionString)
    {
        var result = Validate(environmentName, new CacheOptions
        {
            Environment = environmentName,
            ConnectionString = connectionString,
            AllowInsecureInternalConnection = true,
        });

        Assert.True(result.Failed);
        Assert.Contains("password", result.FailureMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Production_without_tls_and_flag_false_is_rejected()
    {
        const string secret = "super-secret-redis-password";
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = $"redis.internal:6379,password={secret}",
            AllowInsecureInternalConnection = false,
        });

        Assert.True(result.Failed);
        Assert.Contains("AllowInsecureInternalConnection", result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("redis-internal:6379,password=intra-aca-secret")]
    [InlineData("redis-internal:6379,password=intra-aca-secret,abortConnect=false")]
    public void Production_without_tls_but_with_password_and_insecure_internal_flag_succeeds(string connectionString)
    {
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = connectionString,
            AllowInsecureInternalConnection = true,
        });

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Theory]
    [InlineData("redis.example.test:6380,password=secret,ssl=true")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls12")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls13")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls12 | Tls13")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=None")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,abortConnect=false")]
    [InlineData("redis.example.test:6380,password=abortConnect=true,ssl=true")]
    public void Production_with_valid_tls_and_password_succeeds(string connectionString)
    {
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = connectionString,
        });

        Assert.True(result.Succeeded, result.FailureMessage);
    }

    [Theory]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Ssl3")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls11")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Default")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,sslProtocols=Tls11 | Tls12")]
    public void Production_with_weak_or_obsolete_tls_protocol_is_rejected(string connectionString)
    {
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = connectionString,
        });

        Assert.True(result.Failed);
        Assert.Contains("Tls12", result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Production_with_disabled_certificate_revocation_is_rejected()
    {
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = "redis.example.test:6380,password=secret,ssl=true,checkCertificateRevocation=false",
        });

        Assert.True(result.Failed);
        Assert.Contains("CheckCertificateRevocation", result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", result.FailureMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,abortConnect=true")]
    [InlineData("redis.example.test:6380,password=secret,ssl=true,abortConnect=false,abortConnect=true")]
    [InlineData("redis-internal:6379,password=secret,abortConnect=true")]
    public void Production_with_explicit_abort_connect_true_is_rejected(string connectionString)
    {
        var result = Validate("Production", new CacheOptions
        {
            Environment = "Production",
            ConnectionString = connectionString,
            AllowInsecureInternalConnection = true,
        });

        Assert.True(result.Failed);
        Assert.Contains("abortConnect=true", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void Startup_validation_executes_cache_validator_via_dependency_injection()
    {
        using var failingProvider = BuildCachingProvider("Production", new Dictionary<string, string?>
        {
            ["ConnectionStrings:cache"] = "redis.internal:6379,password=secret",
        });

        var error = Assert.Throws<OptionsValidationException>(
            () => failingProvider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("AllowInsecureInternalConnection", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", error.Message, StringComparison.Ordinal);

        using var validInternalProvider = BuildCachingProvider("Production", new Dictionary<string, string?>
        {
            ["ConnectionStrings:cache"] = "redis.internal:6379,password=secret",
            ["Cache:AllowInsecureInternalConnection"] = "true",
        });

        validInternalProvider.GetRequiredService<IStartupValidator>().Validate();

        // Verifica además que RedisConnection siga forzando AbortOnConnectFail = false y no desactive TLS.
        var parsed = RedisConnection.Configuration(new CacheOptions
        {
            Environment = "Production",
            ConnectionString = "redis.example.test:6380,password=secret,ssl=true",
        });
        Assert.False(parsed.AbortOnConnectFail);
        Assert.True(parsed.Ssl);
        Assert.Null(parsed.SslProtocols);
        Assert.True(parsed.CheckCertificateRevocation);
    }

    private static ValidateOptionsResult Validate(string environmentName, CacheOptions options) =>
        new CacheOptionsValidator(new TestHostEnvironment(environmentName)).Validate(null, options);

    private static ServiceProvider BuildCachingProvider(string environmentName, Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment(environmentName));
        services.AddCaching(configuration);
        return services.BuildServiceProvider();
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
