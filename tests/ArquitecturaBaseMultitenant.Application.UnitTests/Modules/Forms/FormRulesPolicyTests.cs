using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormRulesPolicyTests
{
    [Fact]
    public void A_pdf_follows_the_approval_event_and_must_exist_before_an_attachment()
    {
        var build = new FormRuleAction(FormRuleActionKind.BuildPdf);
        var send = new FormRuleAction(FormRuleActionKind.NotifySubmitter) { Text = "Visita {number}", AttachPdf = true };
        var approve = new FormRuleAction(FormRuleActionKind.RequestApproval) { RoleId = Guid.NewGuid() };

        Assert.True(FormRulesPolicy.Check([new(FormRuleEvent.Received, [], [build, send])], []).IsSuccess);
        Assert.True(FormRulesPolicy.Check([new(FormRuleEvent.Received, [], [approve]), new(FormRuleEvent.Approved, [], [build, send])], []).IsSuccess);
        Assert.Equal("Forms.Rules.Invalid", FormRulesPolicy.Check([new(FormRuleEvent.Received, [], [send, build])], []).Error.Code);
        Assert.Equal("Forms.Rules.Invalid", FormRulesPolicy.Check([new(FormRuleEvent.Received, [], [build, approve])], []).Error.Code);
        Assert.Equal("Forms.Rules.Invalid", FormRulesPolicy.Check([new(FormRuleEvent.Rejected, [], [approve])], []).Error.Code);
    }

    [Fact]
    public void Only_presence_applies_to_a_location_and_a_row_field_is_not_an_individual_message_datum()
    {
        var block = Question(FormQuestionType.Rows, "Productos");
        var rowQuestion = Question(FormQuestionType.ShortText, "Producto") with { RowsOf = block.FieldId };
        var location = Question(FormQuestionType.Location, "Ubicación");
        var send = new FormRuleAction(FormRuleActionKind.NotifySubmitter) { Text = $"{{{block.FieldId:D}}}" };
        FormDraftQuestion[] questions = [block, rowQuestion, location];

        Assert.True(FormRulesPolicy.Check([new(FormRuleEvent.Received, [new(location.FieldId, "answered", [])], [send])], questions).IsSuccess);
        Assert.Equal("Forms.Rules.Invalid", FormRulesPolicy.Check(
            [new(FormRuleEvent.Received, [new(location.FieldId, "equals", ["-31, -64"])], [send])], questions).Error.Code);
        var item = send with { Text = $"{{{rowQuestion.FieldId:D}}}" };
        Assert.Equal("Forms.Rules.PlaceholderInvalid", FormRulesPolicy.Check([new(FormRuleEvent.Received, [], [item])], questions).Error.Code);
        Assert.True(FormRulesPolicy.RequiresRecordRead([new(FormRuleEvent.Received, [], [send])]));
    }

    [Fact]
    public void The_boolean_condition_from_the_editor_compares_exactly_one_value()
    {
        var question = Question(FormQuestionType.YesNo, "¿Terminó?");
        var condition = new FormRuleCondition(question.FieldId, "equals", ["true"]);
        var build = new FormRuleAction(FormRuleActionKind.BuildPdf);
        Assert.True(FormRulesPolicy.Check([new(FormRuleEvent.Received, [condition], [build])], [question]).IsSuccess);
        Assert.Equal("Forms.Rules.Invalid", FormRulesPolicy.Check([new(FormRuleEvent.Received,
            [condition with { Values = ["true", "false"] }], [build])], [question]).Error.Code);
    }

    private static FormDraftQuestion Question(FormQuestionType type, string label) =>
        new(Guid.NewGuid(), type, label, null, false, null, null, null, null, null, null, []);
}
