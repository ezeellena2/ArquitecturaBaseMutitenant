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
        var availability = provider.GetRequiredService<HelpdeskAvailability>();
        Assert.False(availability.IsEnabled);
        Assert.False(availability.IsWebhookEnabled);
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
