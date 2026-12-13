using System.Security.Cryptography;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application;
using ArquitecturaBaseMultitenant.Infrastructure;
using ArquitecturaBaseMultitenant.Infrastructure.Identity;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging.Email;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Auth;

/// <summary>
/// Comprueba la validación de Google y correo al arrancar. Exige credenciales cuando corresponden y rechaza
/// transportes de prueba en producción sin imprimir secretos.
/// </summary>
public sealed class StartupConfigurationTests
{
    [Fact]
    public void Development_uses_localtest_me_for_the_main_domain_and_its_subdomains()
    {
        var apiDirectory = Path.Combine(FindRepositoryRoot(), "src", "ArquitecturaBaseMultitenant.Api");
        var configuration = new ConfigurationBuilder().SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json").AddJsonFile("appsettings.Development.json").Build();

        Assert.Equal("https://localtest.me:5174/", configuration["Authentication:Issuer"]);
        Assert.Equal(["https://localtest.me:5174/auth/callback", "https://localtest.me:5174/silent-renew.html"],
            configuration.GetSection("Authentication:Clients:Web:RedirectUris").Get<string[]>() ?? []);
        Assert.Equal(["https://localtest.me:5174/", "https://localtest.me:5174/invitacion"],
            configuration.GetSection("Authentication:Clients:Web:PostLogoutRedirectUris").Get<string[]>() ?? []);
    }

    // Los datos de cada instalación van en user-secrets o variables de entorno, nunca en los json versionados
    // (docs/despliegue/secretos.md): el ClientId de Google, la cuenta de Gmail y los ids de Meta.
    private static readonly string[] InstallationKeys =
    [
        "Authentication:Google:ClientId",
        "Email:Smtp:UserName",
        "Email:Smtp:FromAddress",
        "WhatsApp:PhoneNumberId",
        "WhatsApp:AppId",
        "WhatsApp:EmbeddedSignupConfigId",
    ];

    [Fact]
    public void Development_settings_use_Gmail_and_leave_installation_data_and_credentials_out_of_the_repo()
    {
        var apiDirectory = Path.Combine(FindRepositoryRoot(), "src", "ArquitecturaBaseMultitenant.Api");
        var configuration = new ConfigurationBuilder()
            .SetBasePath(apiDirectory)
            .AddJsonFile("appsettings.json")
            .AddJsonFile("appsettings.Development.json")
            .Build();

        Assert.Equal("Smtp", configuration["Email:Delivery"]);
        Assert.Equal("smtp.gmail.com", configuration["Email:Smtp:Host"]);
        Assert.Equal("587", configuration["Email:Smtp:Port"]);
        Assert.All(InstallationKeys, key => Assert.True(string.IsNullOrEmpty(configuration[key]), $"{key} está en un json versionado."));

        foreach (var file in new[] { "appsettings.json", "appsettings.Development.json" })
        {
            var node = JsonNode.Parse(File.ReadAllText(Path.Combine(apiDirectory, file)))!;
            Assert.Null(node["Authentication"]?["Google"]?["ClientSecret"]);
            Assert.Null(node["Authentication"]?["LoginCode"]?["HashKey"]);
            Assert.Null(node["Authentication"]?["PlatformRecovery"]?["HashKey"]);
            Assert.Null(node["Authentication"]?["PlatformRecovery"]?["PreviousKeys"]);
            Assert.Null(node["Email"]?["Smtp"]?["Password"]);
            Assert.Null(node["WhatsApp"]?["AccessToken"]);
            Assert.Null(node["WhatsApp"]?["AppSecret"]);
            Assert.Null(node["WhatsApp"]?["VerifyToken"]);
        }
    }

    [Fact]
    public void Smtp_without_password_fails_at_startup_and_names_only_the_key()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Delivery"] = "Smtp",
            ["Email:Smtp:Host"] = "smtp.example.test",
            ["Email:Smtp:Port"] = "587",
            ["Email:Smtp:UserName"] = "sender@example.test",
            ["Email:Smtp:FromName"] = "Test",
            ["Email:Smtp:FromAddress"] = "sender@example.test",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        var environment = new TestHostEnvironment();
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddEmail(configuration, environment);
        using var provider = services.BuildServiceProvider();

        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("Email:Smtp:Password", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Pickup_delivery_is_rejected_in_production()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Email:Delivery"] = "PickupDirectory",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddEmail(configuration, new TestHostEnvironment { EnvironmentName = "Production" });
        using var provider = services.BuildServiceProvider();

        var exception = Assert.ThrowsAny<Exception>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("Email:Delivery", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Google_client_id_without_secret_fails_at_startup_and_names_only_the_key()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Authentication:Google:ClientId"] = "public-test-client",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<ApplicationDbContext>();
        services.AddIdentityServices(configuration, new TestHostEnvironment());
        using var provider = services.BuildServiceProvider();

        var exception = Assert.ThrowsAny<Exception>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("Authentication:Google:ClientSecret", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Platform_recovery_hash_key_is_validated_at_startup_and_errors_never_leak_secrets()
    {
        var validKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var previousKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        const string invalidSecret = "too-short-secret-sentinel-value";

        // Falta HashKey -> falla al arrancar nombrando la propiedad.
        var missing = ValidateInfrastructure(new Dictionary<string, string?>());
        var missingError = Assert.Throws<OptionsValidationException>(missing);
        Assert.Contains("HashKey", missingError.Message, StringComparison.Ordinal);

        // HashKey inválida -> falla sin filtrar el valor configurado.
        var invalidPrimary = ValidateInfrastructure(new Dictionary<string, string?>
        {
            ["Authentication:PlatformRecovery:HashKey"] = invalidSecret,
        });
        var primaryError = Assert.Throws<OptionsValidationException>(invalidPrimary);
        Assert.Contains("HashKey", primaryError.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(invalidSecret, primaryError.Message, StringComparison.Ordinal);

        // PreviousKeys con entrada inválida -> falla nombrando PreviousKeys[0] sin filtrar el secreto.
        var invalidPrevious = ValidateInfrastructure(new Dictionary<string, string?>
        {
            ["Authentication:PlatformRecovery:HashKey"] = validKey,
            ["Authentication:PlatformRecovery:PreviousKeys:0"] = Convert.ToBase64String(new byte[16]),
        });
        var previousError = Assert.Throws<OptionsValidationException>(invalidPrevious);
        Assert.Contains("PreviousKeys[0]", previousError.Message, StringComparison.Ordinal);

        // HashKey + PreviousKeys válidas -> arranca limpio.
        ValidateInfrastructure(new Dictionary<string, string?>
        {
            ["Authentication:PlatformRecovery:HashKey"] = validKey,
            ["Authentication:PlatformRecovery:PreviousKeys:0"] = previousKey,
        })();

        static Action ValidateInfrastructure(Dictionary<string, string?> overrides)
        {
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["ConnectionStrings:cache"] = "localhost:6379",
                ["Authentication:Issuer"] = "https://localhost:5174/",
                ["Authentication:Clients:Web:RedirectUris:0"] = "https://localhost:5174/auth/callback",
                ["Authentication:Clients:Web:PostLogoutRedirectUris:0"] = "https://localhost:5174/",
            };
            foreach (var (key, value) in overrides) settings[key] = value;
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(configuration);
            var environment = new TestHostEnvironment();
            services.AddSingleton<IHostEnvironment>(environment);
            services.AddApplication().AddInfrastructure(configuration, environment);
            var provider = services.BuildServiceProvider();
            return () =>
            {
                using (provider) provider.GetRequiredService<IStartupValidator>().Validate();
            };
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "ArquitecturaBaseMultitenant.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root was not found.");
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
