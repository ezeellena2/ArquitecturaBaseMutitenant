using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantAuthoringModelPolicyTests
{
    [Theory]
    [InlineData(null, 8192, false)]
    [InlineData("ordinary", 8192, false)]
    [InlineData("qualified", 2048, false)]
    [InlineData("qualified", 8192, true)]
    public void Only_the_configured_model_with_authoring_capacity_is_qualified(string? selected, int cap, bool expected)
    {
        var options = Options.Create(new AssistantOptions { Authoring = new AssistantAuthoringOptions { ProviderModelId = selected } });
        var (model, effort) = Model(cap);
        Assert.Equal(expected, new AssistantAuthoringModelPolicy(options).IsQualified(model, effort));
    }

    [Theory]
    [InlineData("qualified", null, 8192, false)]
    [InlineData("other", "qualified", 8192, false)]
    [InlineData("qualified", "other", 8192, false)]
    [InlineData("qualified", "qualified", 2048, false)]
    [InlineData("qualified", "qualified", 8192, true)]
    public void Channel_authoring_requires_the_current_channel_model_to_be_qualified(string channel, string? qualification,
        int cap, bool expected)
    {
        var options = Options.Create(new AssistantOptions
        {
            Authoring = new AssistantAuthoringOptions { ProviderModelId = "qualified" },
            Channel = new AssistantChannelOptions { ProviderModelId = channel, AuthoringQualifiedProviderModelId = qualification },
        });
        var (model, effort) = Model(cap);
        Assert.Equal(expected, new AssistantAuthoringModelPolicy(options).IsQualifiedForChannel(model, effort));
    }

    private static (AssistantModelPriceResponse Model, AssistantEffort Effort) Model(int cap)
    {
        var effort = Enum.GetValues<AssistantEffort>()[0];
        var price = new Money(1m, CurrencyCode.Create("USD").Value);
        var technical = new AssistantModelTechnicalResponse(true, true, true, true, true, [effort],
            AssistantTechnicalLimits.MaxInputTokens, cap, price, price, price, null);
        var model = new AssistantModelPriceResponse(Guid.NewGuid(), "Calificado", AssistantProvider.Anthropic, "qualified",
            price, price, true, 0, technical);

        return (model, effort);
    }
}
