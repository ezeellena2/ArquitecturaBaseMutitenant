using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantChannelAuthoringIntentTests
{
    [Theory]
    [InlineData("form", false, (int)AssistantChannelAuthoringIntent.Form)]
    [InlineData("catalog", false, (int)AssistantChannelAuthoringIntent.Catalog)]
    [InlineData("continue", true, (int)AssistantChannelAuthoringIntent.Continue)]
    [InlineData("continue", false, (int)AssistantChannelAuthoringIntent.Normal)]
    [InlineData("normal", true, (int)AssistantChannelAuthoringIntent.Normal)]
    [InlineData("uncertain", true, (int)AssistantChannelAuthoringIntent.Normal)]
    [InlineData("clarify", false, (int)AssistantChannelAuthoringIntent.Clarify)]
    public void ClassifierAcceptsOnlyKnownIntentWithItsPrerequisites(string value, bool hasContinuation, int expected)
    {
        var call = Call(new Dictionary<string, object?> { ["intent"] = JsonSerializer.SerializeToElement(value) });
        Assert.Equal((AssistantChannelAuthoringIntent)expected, AssistantChannelAuthoringIntentPolicy.Parse([call], hasContinuation));
    }

    [Fact]
    public void MalformedOrConflictingOutputsKeepNormalProcessing()
    {
        var call = Call(new Dictionary<string, object?> { ["intent"] = "catalog" });
        var extra = Call(new Dictionary<string, object?> { ["intent"] = "catalog", ["catalogId"] = Guid.NewGuid() });
        var unexpected = new FunctionCallContent("test", AssistantAuthoringTools.ProposeCatalog, new Dictionary<string, object?>());

        Assert.Equal(AssistantChannelAuthoringIntent.Normal, AssistantChannelAuthoringIntentPolicy.Parse([], false));
        Assert.Equal(AssistantChannelAuthoringIntent.Normal, AssistantChannelAuthoringIntentPolicy.Parse([call, call], false));
        Assert.Equal(AssistantChannelAuthoringIntent.Normal, AssistantChannelAuthoringIntentPolicy.Parse([extra], false));
        Assert.Equal(AssistantChannelAuthoringIntent.Normal, AssistantChannelAuthoringIntentPolicy.Parse([unexpected], false));
    }

    [Fact]
    public void FormIntentCannotProposeCatalogAndCatalogIntentCannotProposeForm()
    {
        Assert.False(AssistantChannelAuthoringIntentPolicy.Offers(AssistantChannelAuthoringIntent.Form, AssistantAuthoringTools.ProposeCatalog));
        Assert.False(AssistantChannelAuthoringIntentPolicy.Offers(AssistantChannelAuthoringIntent.Catalog, AssistantAuthoringTools.ProposeForm));
        Assert.True(AssistantChannelAuthoringIntentPolicy.Offers(AssistantChannelAuthoringIntent.Catalog, AssistantAuthoringTools.ReadForms));
    }

    [Theory]
    [InlineData("¿Qué datos tendría que pedir?", "¿Qué datos tendría que pedir?")]
    [InlineData("¿Qué datos? ¿Para quién?", null)]
    [InlineData("¿Qué tres datos?\nMás datos", null)]
    [InlineData("¿Qué 3 datos?", null)]
    [InlineData("¿Qué datos ves en https://example.invalid?", null)]
    [InlineData("No hay pregunta", null)]
    public void The_question_is_single_plain_text_with_no_numbers(string supplied, string? expected)
    {
        var call = Call(new Dictionary<string, object?> { ["intent"] = "clarify", ["question"] = supplied });

        Assert.Equal(AssistantChannelAuthoringIntent.Clarify, AssistantChannelAuthoringIntentPolicy.Parse([call], false));
        Assert.Equal(expected, AssistantChannelAuthoringIntentPolicy.Question(call));
    }

    private static FunctionCallContent Call(Dictionary<string, object?> arguments) => new("test", "classify_channel_authoring", arguments);
}
