using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Tools.Business;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantHomeAuthoringToolTests
{
    [Theory]
    [InlineData("""{"intent":"form"}""", AssistantHomeAuthoringKind.Form)]
    [InlineData("""{"intent":"catalog"}""", AssistantHomeAuthoringKind.Catalog)]
    [InlineData("""{"intent":"continue"}""", AssistantHomeAuthoringKind.Continue)]
    [InlineData("""{"intent":"form","body":"omit"}""", null)]
    [InlineData("""{"intent":"continue","proposalId":"foreign"}""", null)]
    [InlineData("""{"intent":"Form"}""", null)]
    [InlineData("""{"intent":17}""", null)]
    [InlineData("null", null)]
    public void An_ordinary_model_cannot_send_a_draft_or_choose_the_previous_proposal(string json, AssistantHomeAuthoringKind? expected)
    {
        using var document = JsonDocument.Parse(json);

        Assert.Equal(expected, AssistantHomeAuthoringTool.ReadKind(document.RootElement));
    }

    [Fact]
    public void The_seal_never_exposes_authoring_tools_to_the_ordinary_action_or_authoring_selection()
    {
        var keys = AssistantHomeAuthoringTool.Seal([AssistantAuthoringTools.ProposeForm]).ToArray();

        Assert.Empty(AssistantAuthoringTools.WithoutAuthoring(keys));
        Assert.Empty(AssistantAuthoringTools.ReadSealed(keys));
        Assert.Contains(AssistantAuthoringTools.ProposeForm, AssistantHomeAuthoringTool.ReadSealed(keys));
    }
}
