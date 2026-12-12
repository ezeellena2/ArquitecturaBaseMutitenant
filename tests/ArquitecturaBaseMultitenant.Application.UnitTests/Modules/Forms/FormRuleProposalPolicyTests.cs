using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRuleProposalPolicyTests
{
    [Fact]
    public void An_operator_chooses_the_recipient_of_a_drafted_rule()
    {
        var draft = new StructuredRuleDraft(JsonSerializer.Deserialize<JsonElement>("""
            {"event":"Received","conditions":[],"actions":[
                {"kind":"SendEmail","text":"Revisá la visita","emailRecipient":{"kind":"Address","address":"invented@example.test"}},
                {"kind":"RequestApproval","roleId":"10000000-0000-4000-8000-000000000002"}]}
            """));
        var rule = FormRuleProposalPolicy.Read(draft, []);
        Assert.True(rule.IsSuccess, rule.Error.Code);
        Assert.Null(rule.Value.Actions[0].EmailRecipient!.Address);
        Assert.Null(rule.Value.Actions[1].RoleId);
        Assert.True(FormRulesPolicy.Check([rule.Value], []).IsFailure);
    }

    [Fact]
    public void A_missing_action_cannot_default_to_a_request_for_approval()
    {
        var draft = new StructuredRuleDraft(JsonSerializer.Deserialize<JsonElement>(
            """{"event":"Received","conditions":[],"actions":[{}]}"""));
        Assert.Equal("Forms.Rules.Invalid", FormRuleProposalPolicy.Read(draft, []).Error.Code);
    }

    [Theory]
    [InlineData("20000000-0000-4000-8000-000000000001", "Forms.Rules.Invalid")]
    [InlineData("10000000-0000-4000-8000-000000000001", "Forms.Rules.OptionUnavailable")]
    public void A_draft_cannot_invent_fields_or_choices(string fieldId, string code)
    {
        var choice = new FormDraftQuestion(Guid.Parse("10000000-0000-4000-8000-000000000001"), FormQuestionType.Choice,
            "Urgencia", null, false, null, null, null, null, null, null, [new(Guid.NewGuid(), "Alta")]);
        var draft = new StructuredRuleDraft(JsonSerializer.Deserialize<JsonElement>($$"""
            {"event":"Received","conditions":[{"fieldId":"{{fieldId}}","operator":"in","values":["30000000-0000-4000-8000-000000000001"]}],
             "actions":[{"kind":"RequestApproval"}]}
            """));
        Assert.Equal(code, FormRuleProposalPolicy.Read(draft, [choice]).Error.Code);
    }
}
