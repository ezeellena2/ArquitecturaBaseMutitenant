using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Text.Json.Nodes;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Assistant;

public sealed class AssistantStartupTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Invalid_runtime_durations_are_rejected_at_startup(int seconds)
    {
        var options = new AssistantOptions { TurnTimeout = TimeSpan.FromSeconds(seconds) };
        var validator = new AssistantOptionsValidator(new EnvironmentStub());
        Assert.True(validator.Validate(null, options).Failed);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("2027-01-10T12:00:00Z", false)]
    public void The_change_button_cannot_be_turned_on_without_the_date_its_notice_was_shown(string? since, bool rejected)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistant:Channel:PersonActionsEnabled"] = "true",
            ["Assistant:Channel:PersonActionsAllowedSinceUtc"] = since,
        }).Build();
        var options = new AssistantOptions();
        configuration.GetSection(AssistantOptions.SectionName).Bind(options);
        Assert.Equal(rejected, new AssistantOptionsValidator(new EnvironmentStub()).Validate(null, options).Failed);
    }

    [Fact]
    public void Technical_timings_are_internal_and_external_configuration_cannot_override_them()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistant:LeaseDuration"] = "00:00:01",
            ["Assistant:ReservationLeaseDuration"] = "00:00:00",
            ["Assistant:LeaseHeartbeatInterval"] = "00:00:45",
            ["Assistant:FinalizationTimeout"] = "00:00:01",
            ["Assistant:StreamHeartbeatInterval"] = "00:00:01",
            ["Assistant:UnconfirmedFileGrace"] = "00:00:01",
        }).Build();
        var options = new AssistantOptions();
        configuration.GetSection(AssistantOptions.SectionName).Bind(options);

        Assert.Equal(TimeSpan.FromSeconds(45), options.LeaseDuration);
        Assert.Equal(TimeSpan.FromSeconds(10), options.ReservationLeaseDuration);
        Assert.Equal(TimeSpan.FromSeconds(10), options.LeaseHeartbeatInterval);
        Assert.Equal(TimeSpan.FromSeconds(15), options.FinalizationTimeout);
        Assert.Equal(TimeSpan.FromSeconds(15), options.StreamHeartbeatInterval);
        Assert.Equal(TimeSpan.FromHours(24), options.UnconfirmedFileGrace);
        Assert.True(options.LeaseHeartbeatInterval < options.LeaseDuration);
        Assert.True(options.ReservationLeaseDuration <= options.LeaseDuration);
        Assert.False(new AssistantOptionsValidator(new EnvironmentStub()).Validate(null, options).Failed);
    }
    [Theory]
    [InlineData("Production", false, false)]
    [InlineData("Development", false, false)]
    [InlineData("E2E", false, false)]
    [InlineData("Testing", false, true)]
    [InlineData("E2E", true, true)]
    public void Fake_is_restricted_to_testing_or_an_explicitly_isolated_e2e_host(string environment, bool isolated, bool allowed)
    {
        using var provider = Provider(environment, true, isolated);
        if (allowed) provider.GetRequiredService<IStartupValidator>().Validate();
        else Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Fact]
    public void Missing_provider_key_does_not_fail_startup_or_create_a_client()
    {
        using var provider = Provider("Production", false, false);
        provider.GetRequiredService<IStartupValidator>().Validate();
        Assert.Null(provider.GetRequiredService<IOptions<AssistantOptions>>().Value.Platform.ApiKey);
        Assert.Null(provider.GetService<Microsoft.Extensions.AI.IChatClient>());
        var references = provider.GetRequiredService<IAssistantProviderCatalog>();
        Assert.Equal(4, references.All.Count);
        Assert.All(references.All, row => Assert.Equal("USD", row.InputPerMillion.Currency.Value));
        Assert.Equal(0.25m, references.Find("claude-fable-5-1")!.CacheReadPerMillion.Amount);
        Assert.Equal(100000, references.Find("claude-haiku-5-5")!.LongPromptThreshold);
        Assert.Equal(0.05m, references.Find("claude-haiku-5-5")!.LongCacheReadPerMillion!.Amount);
    }

    [Fact]
    public void Obsolete_external_file_setting_does_not_extend_the_initial_presets_or_touch_the_filesystem()
    {
        using var provider = Provider("Testing", false, false, "not-an-absolute-file");
        var references = provider.GetRequiredService<IAssistantProviderCatalog>();
        Assert.Equal(4, references.InitialModels.Count);
        Assert.Null(references.Find("isolated-compatible-model"));
        Assert.All(references.InitialModels, value =>
        {
            Assert.True(value.AdaptiveThinking);
            Assert.Equal(1000000, value.MaxInputTokens);
            Assert.Equal(128000, value.MaxOutputTokens);
        });
    }

    [Theory]
    [InlineData("currency", "\"bad\"")]
    [InlineData("currency", "\"EUR\"")]
    [InlineData("revision", "\" \"")]
    [InlineData("providerModelId", "\"\"")]
    [InlineData("nameEs", "\"\"")]
    [InlineData("nameEn", "\"\"")]
    [InlineData("inputPerMillion", "-1")]
    [InlineData("cacheReadPerMillion", "-0.1")]
    [InlineData("efforts", "[]")]
    [InlineData("efforts", "[\"Low\",\"Low\"]")]
    [InlineData("efforts", "[\"999\"]")]
    [InlineData("longPromptThreshold", "100000")]
    [InlineData("longInputPerMillion", "2")]
    public void Invalid_bootstrap_metadata_is_rejected(string property, string value)
    {
        var row = JsonNode.Parse("""
                {"currency":"USD","revision":"fixture-v2","providerModelId":"isolated-model","nameEs":"Prueba","nameEn":"Test","inputPerMillion":1,"outputPerMillion":2,"cacheWrite5MinutesPerMillion":1.25,"cacheWrite1HourPerMillion":2,"cacheReadPerMillion":0.1,"text":true,"images":true,"pdf":true,"tools":true,"adaptiveThinking":true,"maxInputTokens":1000000,"maxOutputTokens":128000,"efforts":["Low"]}
                """)!;
        row[property] = JsonNode.Parse(value);
        using var document = System.Text.Json.JsonDocument.Parse(row.ToJsonString());
        Assert.Throws<InvalidOperationException>(() => AssistantProviderCatalog.Read(document.RootElement, null));
    }

    private static ServiceProvider Provider(string environment, bool fake, bool isolated, string? references = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new EnvironmentStub { EnvironmentName = environment });
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistant:UseFakeChatClient"] = fake.ToString(),
            ["Assistant:IsolatedE2E"] = isolated.ToString(),
            ["Assistant:ProviderReferenceFile"] = references,
        }).Build());
        ArquitecturaBaseMultitenant.Application.Modules.Assistant.AssistantModule.AddAssistantModule(services);
        AssistantModule.AddAssistantModule(services);
        return services.BuildServiceProvider();
    }
    private sealed class EnvironmentStub : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Testing";
        public string ApplicationName { get; set; } = "AssistantStartupTests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
