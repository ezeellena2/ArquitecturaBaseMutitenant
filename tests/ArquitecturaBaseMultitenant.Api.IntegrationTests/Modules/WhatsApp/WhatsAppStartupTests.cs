using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppStartupTests
{
    /// <summary>
    /// Desde la E11 el webhook es de la instalación (también lo usan los números de las organizaciones) y depende solo de
    /// sus dos secretos; si el número de Plataforma atiende lo decide el número conectado, no la configuración.
    /// </summary>
    [Theory]
    [InlineData(false, false, false, false)]
    [InlineData(false, false, true, true)]
    [InlineData(true, true, false, false)]
    [InlineData(true, true, true, true)]
    public void Webhook_availability_requires_both_secrets_with_or_without_a_configured_number(bool number, bool token, bool app, bool verify)
    {
        using var provider = Provider(number, token, app, verify);
        provider.GetService<IStartupValidator>()?.Validate();
        var availability = provider.GetRequiredService<IWhatsAppAvailability>();
        Assert.Equal(app && verify, availability.IsWebhookEnabled);
        Assert.Equal(availability.IsWebhookEnabled, Assert.Single(provider.GetServices<IInstalledModuleRouteAvailability>(),
            value => value.Key == WhatsAppApiModule.WebhookRoute).IsAvailable);
    }
    [Theory]
    [InlineData(true, false, false, false, "WhatsApp:AccessToken")]
    [InlineData(true, true, true, false, "WhatsApp:VerifyToken")]
    [InlineData(true, true, false, true, "WhatsApp:AppSecret")]
    [InlineData(false, false, true, false, "WhatsApp:VerifyToken")]
    [InlineData(false, false, false, true, "WhatsApp:AppSecret")]
    public void Missing_keys_fail_startup_without_revealing_values(bool number, bool token, bool app, bool verify, string expected)
    {
        using var provider = Provider(number, token, app, verify);
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fixture-secret", error.Message, StringComparison.Ordinal);
    }
    [Fact]
    public void Removed_module_has_no_installed_route_availability()
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        Assert.Empty(provider.GetServices<IInstalledModuleRouteAvailability>());
    }
    [Fact]
    public void Defaults_follow_operations()
    {
        var options = new WhatsAppOptions();
        Assert.Equal("v26.0", options.GraphApiVersion); Assert.Equal(["AR"], options.AllowedCountries);
        Assert.Equal(100, options.DailyAuthCodeLimit);
        Assert.Equal("invitacion_organizacion", options.Templates.Invitation);
    }
    [Fact]
    public void Configured_country_array_replaces_the_default_instead_of_appending()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:AllowedCountries:0"] = "US",
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(); services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System); // El reloj lo registra el núcleo, no el módulo.
        WhatsAppInfrastructureModule.AddWhatsAppModule(services, configuration);
        using var provider = services.BuildServiceProvider();
        Assert.Equal(["US"], provider.GetRequiredService<IWhatsAppChannelSettings>().ConfiguredCountries);
    }

    [Theory]
    [InlineData("Production", "short-secret-token", false)]
    [InlineData("Production", "   short-secret-token                  ", false)]
    [InlineData("Production", "0123456789abcdef0123456789abcdef", true)]
    [InlineData("Development", "fixture-verify", true)]
    [InlineData("Testing", "fixture-verify", true)]
    public void VerifyToken_enforces_minimum_length_only_outside_development_and_testing(
        string environmentName, string verifyToken, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:AppSecret"] = "fixture-secret",
            ["WhatsApp:VerifyToken"] = verifyToken,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IHostEnvironment>(new TestEnvironment(environmentName));
        WhatsAppInfrastructureModule.AddWhatsAppModule(services, configuration);
        using var provider = services.BuildServiceProvider();

        if (valid)
        {
            provider.GetRequiredService<IStartupValidator>().Validate();
        }
        else
        {
            var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
            Assert.Contains("WhatsApp:VerifyToken", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(verifyToken.Trim(), error.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(true, false, true, true, new[] { "WhatsApp:EmbeddedSignupConfigId" })]
    [InlineData(false, true, true, true, new[] { "WhatsApp:AppId" })]
    [InlineData(true, true, false, false, new[] { "WhatsApp:AppSecret", "WhatsApp:VerifyToken" })]
    [InlineData(true, true, true, false, new[] { "WhatsApp:VerifyToken" })]
    [InlineData(true, true, false, true, new[] { "WhatsApp:AppSecret" })]
    public void Embedded_signup_requires_app_id_config_id_and_both_webhook_secrets(
        bool appId, bool configId, bool appSecret, bool verifyToken, string[] expectedKeys)
    {
        using var provider = Provider(number: false, token: false, app: appSecret, verify: verifyToken, appId: appId, configId: configId);
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
        foreach (var key in expectedKeys)
            Assert.Contains(key, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("fixture-secret", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Embedded_signup_with_all_four_keys_passes_validation_and_exposes_signup_config()
    {
        using var provider = Provider(number: false, token: false, app: true, verify: true, appId: true, configId: true);
        provider.GetRequiredService<IStartupValidator>().Validate();
        var signup = provider.GetRequiredService<IWhatsAppChannelSettings>().Signup;
        Assert.NotNull(signup);
        Assert.Equal(("fixture-app-id", "fixture-config-id"), (signup.AppId, signup.ConfigId));
    }

    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private static ServiceProvider Provider(bool number, bool token, bool app, bool verify, bool appId = false, bool configId = false)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["WhatsApp:PhoneNumberId"] = number ? "fixture-number" : null,
            ["WhatsApp:AccessToken"] = token ? "fixture-secret" : null,
            ["WhatsApp:AppSecret"] = app ? "fixture-secret" : null,
            ["WhatsApp:VerifyToken"] = verify ? "fixture-secret" : null,
            ["WhatsApp:AppId"] = appId ? "fixture-app-id" : null,
            ["WhatsApp:EmbeddedSignupConfigId"] = configId ? "fixture-config-id" : null,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging(); services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(TimeProvider.System); // El reloj lo registra el núcleo, no el módulo.
        WhatsAppInfrastructureModule.AddWhatsAppModule(services, configuration);
        WhatsAppApiModule.AddWhatsAppModule(services);
        return services.BuildServiceProvider();
    }
}
