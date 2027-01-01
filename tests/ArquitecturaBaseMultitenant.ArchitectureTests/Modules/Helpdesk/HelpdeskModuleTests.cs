using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>El catálogo y las rutas globales comparten la disponibilidad de Soporte en esta instalación.</summary>
public sealed class HelpdeskModuleTests
{
    [Fact]
    public void No_jira_configuration_hides_the_module_and_its_global_routes()
    {
        var configuration = new ConfigurationBuilder().Build();
        using var provider = new ServiceCollection().AddHelpdeskModule(configuration).BuildServiceProvider();
        Assert.Empty(provider.GetServices<IFeatureDefinitionContributor>());
        Assert.Empty(provider.GetServices<IAssistantScreenSource>());
        Assert.Empty(provider.GetServices<IReadCapabilitySource>());
        var availability = provider.GetRequiredService<HelpdeskAvailability>();
        Assert.False(availability.IsEnabled);
        Assert.False(availability.IsWebhookEnabled);
    }

    [Fact]
    public void Installed_screens_only_reread_the_authorized_summary_from_a_detail()
    {
        using var provider = new ServiceCollection().AddHelpdeskModule(HelpdeskTestConfiguration.Create()).BuildServiceProvider();
        var screens = Assert.Single(provider.GetServices<IAssistantScreenSource>()).Screens;
        Assert.Equal(7, screens.Count);
        var preferences = Assert.Single(screens, screen => screen.Route == "/org/avisos/preferencias");
        Assert.Equal("business.helpdesk.noticePreferences", preferences.Key);
        Assert.Equal("helpdesk", preferences.Module);
        Assert.Null(preferences.AnyOfPermissions);
        Assert.Equal(4, screens.SelectMany(screen => screen.HelpTopics).Distinct(StringComparer.Ordinal).Count());
        foreach (var screen in screens)
        {
            if (screen.Key == "business.helpdesk.detail")
            {
                Assert.Equal("my_helpdesk_request", screen.Record?.Read);
                Assert.Equal(Permissions.Helpdesk.Request, screen.Record?.RequiredPermission);
                Assert.Equal("id", screen.Record?.Parameter);
            }
            else if (screen.Key == "platform.helpdesk.detail")
            {
                Assert.Equal("platform_helpdesk_requests", screen.Record?.Read);
                Assert.Equal("requestId", screen.Record?.Parameter);
                Assert.Equal(PlatformPermissions.Helpdesk.Read, screen.Record?.RequiredPermission);
            }
            else
                Assert.Null(screen.Record);
            Assert.Single(screen.HelpTopics);
            if (screen.Key is "business.helpdesk" or "business.helpdesk.detail")
                Assert.Equal([Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll], screen.AnyOfPermissions);
            else
                Assert.Equal(screen.Key switch
                {
                    "business.helpdesk.new" or "business.helpdesk.noticePreferences" => Permissions.Helpdesk.Request,
                    "platform.helpdesk.settings" => PlatformPermissions.Settings.Manage,
                    _ => PlatformPermissions.Helpdesk.Read,
                }, Assert.Single(screen.Permissions));
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData("synthetic", true)]
    public void Only_businesses_can_enable_support_and_the_webhook_needs_its_own_secret(string? secret, bool webhook)
    {
        var configuration = HelpdeskTestConfiguration.Create();
        configuration["Helpdesk:Jira:WebhookSecret"] = secret;
        using var provider = new ServiceCollection().AddHelpdeskModule(configuration).BuildServiceProvider();
        var feature = Assert.Single(provider.GetServices<IFeatureDefinitionContributor>().SelectMany(item => item.Definitions));
        Assert.Equal(new FeatureDefinition("helpdesk", FeatureScope.Business, false), feature);
        var availability = provider.GetRequiredService<HelpdeskAvailability>();
        Assert.True(availability.IsEnabled);
        Assert.Equal(webhook, availability.IsWebhookEnabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Support_can_start_before_platform_connects_Jira(string? empty)
    {
        var configuration = HelpdeskTestConfiguration.Create();
        configuration["Helpdesk:Jira:BaseUrl"] = empty;
        configuration["Helpdesk:Jira:AccountEmail"] = empty;
        configuration["Helpdesk:Jira:ApiToken"] = empty;
        using var provider = new ServiceCollection().AddHelpdeskModule(configuration).BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
        Assert.True(provider.GetRequiredService<HelpdeskAvailability>().IsEnabled);
    }

    [Theory]
    [InlineData("Helpdesk:Jira:BaseUrl", "http://example.test")]
    [InlineData("Helpdesk:Jira:BaseUrl", "https://user@example.test")]
    [InlineData("Helpdesk:Jira:ProjectKey", " ")]
    [InlineData("Helpdesk:Jira:ProblemIssueTypeId", "")]
    [InlineData("Helpdesk:Jira:ImprovementIssueTypeId", null)]
    [InlineData("Helpdesk:Jira:AccountEmail", "invalid")]
    [InlineData("Helpdesk:Jira:ApiToken", " ")]
    [InlineData("Helpdesk:CustomerLabel", "")]
    public void Partial_configuration_stops_startup_without_disclosing_values(string key, string? value)
    {
        var configuration = HelpdeskTestConfiguration.Create();
        configuration[key] = value;
        using var provider = new ServiceCollection().AddHelpdeskModule(configuration).BuildServiceProvider();
        var error = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains(key, error.Message);
        Assert.DoesNotContain("synthetic", error.ToString());
        Assert.DoesNotContain("@example.test", error.ToString());
    }
}
