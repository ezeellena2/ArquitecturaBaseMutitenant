using System.Text.Json;
using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowEmailTests
{
    [Fact]
    public void Email_uses_the_R12_control_and_validates_and_normalizes_replies()
    {
        var email = Question(StructuredQuestionType.Email, "Correo");
        var built = WhatsAppFlowBuilder.Build(Version(email));

        Assert.Equal("flow-static-7.3-r12", built.Profile);
        var screens = JsonNode.Parse(built.FlowJson)!["screens"]!.AsArray();
        var controls = screens[0]!["layout"]!["children"]![0]!["children"]!.AsArray();
        var control = Assert.Single(controls, node => (string?)node!["type"] == "TextInput");
        Assert.Equal("email", (string?)control!["input-type"]);

        var accepted = Reply("  ANA@Ñandú.com.ar  ");
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, accepted.Outcome);
        Assert.Equal("ana@xn--and-6ma2c.com.ar", Assert.Single(accepted.Values!).Email?.Value);
        var rejected = Reply("ana@ejemplo");
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, rejected.Outcome);
        Assert.Equal("Users.Email.Invalid", rejected.ErrorCode);
        Assert.Equal(email.Label, rejected.ErrorFieldLabel);

        const string older = "flow-static-7.3-r11";
        var mismatched = WhatsAppFlowReplyVerifier.Verify("{}", older,
            built.FieldMapJson.Replace(built.Profile, older, StringComparison.Ordinal), "es-AR", offerJson: null);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.UnknownProfile, mismatched.Outcome);

        WhatsAppFlowReplyVerification Reply(string value)
        {
            var payload = JsonSerializer.Serialize(new Dictionary<string, string> { [WhatsAppFlowBuilder.FieldKey(email.FieldId)] = value });
            return WhatsAppFlowReplyVerifier.Verify(payload, built.Profile, built.FieldMapJson, "es-AR", offerJson: null);
        }
    }

    [Fact]
    public void Canonical_email_equality_is_not_generated_as_raw_string_comparison_in_a_Flow()
    {
        var email = Question(StructuredQuestionType.Email, "Correo");
        var dependent = Question(StructuredQuestionType.ShortText, "Aclaración") with
        {
            VisibleIf = [new(email.FieldId, "equals", ["ana@example.test"])],
        };

        var checkedFlow = WhatsAppFlowBuilder.Check(Version(email, dependent));

        var issue = Assert.Single(checkedFlow.Issues);
        Assert.Equal("questions.1.visibleIf.0", issue.Path);
        Assert.Equal("email", issue.Reason);
        Assert.Empty(WhatsAppFlowBuilder.Check(Version(email, dependent with
        {
            VisibleIf = [new(email.FieldId, "answered", [])],
        })).Issues);
    }

    private static StructuredFormVersion Version(params StructuredFormQuestion[] questions) => new(Guid.NewGuid(), Guid.NewGuid(), 1,
        "CON", "Consulta", StructuredFormAudience.Both, "Enviar", questions, [], new string('1', 64));

    private static StructuredFormQuestion Question(StructuredQuestionType type, string label) =>
        new(Guid.NewGuid(), type, label, null, true, null, null, null, null, null, null, []);
}
