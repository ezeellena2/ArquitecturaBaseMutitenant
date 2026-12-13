using System.Text.Json.Nodes;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppFlowPrefillTests
{
    [Fact]
    public void A_document_version_uses_r14_and_switches_visibility_without_prefilling_a_media_picker()
    {
        var file = Question(StructuredQuestionType.Document) with { Required = true, MinFiles = 1, MaxFiles = 1 };
        var version = Version([file]);
        var r13 = WhatsAppFlowBuilder.BuildPublishedProfile(version);
        var r14 = WhatsAppFlowBuilder.BuildPublishedProfile(version with { ReadsDocuments = true, DocumentAttachmentFieldId = file.FieldId });

        Assert.Equal(WhatsAppFlowLimits.PrefillProfile, r13.Profile);
        Assert.DoesNotContain(WhatsAppFlowBuilder.DocumentRetainedVisible, r13.FlowJson, StringComparison.Ordinal);
        Assert.Equal(WhatsAppFlowLimits.DocumentProfile, r14.Profile);
        var document = JsonNode.Parse(r14.FlowJson)!;
        var first = document["screens"]!.AsArray()[0]!;
        var form = first["layout"]!["children"]!.AsArray().First(item => item!["type"]!.GetValue<string>() == "Form")!;
        var children = form["children"]!.AsArray();
        var picker = children.First(item => item!["type"]!.GetValue<string>() == "DocumentPicker")!;
        var retained = children.First(item => item!["type"]!.GetValue<string>() == "If")!;
        Assert.Equal("${data.sys_doc_picker}", picker["visible"]!.GetValue<string>());
        Assert.Equal("${data.sys_doc_retained}", retained["condition"]!.GetValue<string>());
        Assert.Null(form["init-values"]);
        Assert.Contains(WhatsAppFlowBuilder.FieldKey(file.FieldId), r14.FieldMapJson, StringComparison.Ordinal);

        var withoutLink = WhatsAppFlowReplyVerifier.Verify("{}", r14.Profile, r14.FieldMapJson, "es-AR", offerJson: null);
        var withLink = WhatsAppFlowReplyVerifier.Verify("{}", r14.Profile, r14.FieldMapJson, "es-AR", offerJson: null, file.FieldId);
        var otherField = WhatsAppFlowReplyVerifier.Verify("{}", r14.Profile, r14.FieldMapJson, "es-AR", offerJson: null, Guid.CreateVersion7());
        var oldProfile = WhatsAppFlowReplyVerifier.Verify("{}", r13.Profile, r13.FieldMapJson, "es-AR", offerJson: null, file.FieldId);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, withoutLink.Outcome);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Verified, withLink.Outcome);
        Assert.Empty(withLink.Files!);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, otherField.Outcome);
        Assert.Equal(WhatsAppFlowReplyVerifyOutcome.Rejected, oldProfile.Outcome);
    }

    [Fact]
    public void An_r13_binding_prefills_only_the_offered_scalar_values_and_keeps_r12_unmodified()
    {
        var item = Guid.NewGuid();
        var catalog = Guid.NewGuid();
        var text = Question(StructuredQuestionType.ShortText) with { MaxLength = 30 };
        var choice = Question(StructuredQuestionType.Choice) with { CatalogId = catalog };
        var number = Question(StructuredQuestionType.Number) with { Decimals = 3 };
        var date = Question(StructuredQuestionType.Date);
        var yesNo = Question(StructuredQuestionType.YesNo);
        var email = Question(StructuredQuestionType.Email);
        var photo = Question(StructuredQuestionType.Photo) with { PhotoSource = StructuredPhotoSource.CameraOrGallery, MinFiles = 0, MaxFiles = 1 };
        var document = Question(StructuredQuestionType.Document) with { MinFiles = 0, MaxFiles = 1 };
        var multi = Question(StructuredQuestionType.MultiChoice) with { Options = [new(Guid.NewGuid(), "Alternativa")] };
        var version = Version([text, choice, number, date, yesNo, email, photo, document, multi]);
        var options = new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>
        {
            [choice.FieldId] = [new WhatsAppFlowRuntimeOption("o7", "Repuesto", ItemId: item)],
        };
        StructuredCapturedValue[] proposed =
        [
            new(text.FieldId, Text: "Detalle"),
            new(choice.FieldId, Choices: [new(item, "Nombre no confiable", catalog)]),
            new(number.FieldId, Number: 1.234m),
            new(date.FieldId, Date: new DateOnly(2026, 12, 12)),
            new(yesNo.FieldId, Bool: true),
            new(photo.FieldId, Text: "ignore"),
            new(document.FieldId, Text: "ignore"),
            new(multi.FieldId, Choices: [new(multi.Options[0].ChoiceId, "Alternativa")]),
        ];
        var built = WhatsAppFlowBuilder.BuildPublishedProfile(version);
        var data = new JsonObject();

        Assert.Equal(WhatsAppFlowLimits.PrefillProfile, built.Profile);
        Assert.Contains("init-values", built.FlowJson, StringComparison.Ordinal);
        var accepted = WhatsAppFlowPrefillPolicy.Append(Binding(version, built), version, options, proposed, "es-AR", data);
        var initial = Assert.IsType<JsonObject>(data["prefill_FORM"]);
        Assert.Equal("Detalle", initial[WhatsAppFlowBuilder.FieldKey(text.FieldId)]!.GetValue<string>());
        Assert.Equal("o7", initial[WhatsAppFlowBuilder.FieldKey(choice.FieldId)]!.GetValue<string>());
        Assert.Equal("1,234", initial[WhatsAppFlowBuilder.FieldKey(number.FieldId)]!.GetValue<string>());
        Assert.Equal("2026-12-12", initial[WhatsAppFlowBuilder.FieldKey(date.FieldId)]!.GetValue<string>());
        Assert.Equal("true", initial[WhatsAppFlowBuilder.FieldKey(yesNo.FieldId)]!.GetValue<string>());
        Assert.Equal(5, accepted.Count);
        Assert.Contains(accepted, value => value.FieldId == choice.FieldId && value.Value == "Repuesto" && value.ItemId == item);
        Assert.Contains(accepted, value => value.FieldId == number.FieldId && value.Value == "1.234" && value.Label == number.Label);
        Assert.DoesNotContain(accepted, value => value.FieldId == multi.FieldId || value.FieldId == photo.FieldId || value.FieldId == document.FieldId);

        var legacy = WhatsAppFlowBuilder.Build(version);
        var empty = new JsonObject();
        Assert.Equal(WhatsAppFlowLimits.EmailProfile, legacy.Profile);
        Assert.DoesNotContain("init-values", legacy.FlowJson, StringComparison.Ordinal);
        Assert.Empty(WhatsAppFlowPrefillPolicy.Append(Binding(version, legacy), version, options, proposed, "es-AR", empty));
        Assert.Empty(empty);
    }

    [Fact]
    public void Conditions_and_the_select_that_sets_the_visibility_flag_cannot_receive_values()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var control = Question(StructuredQuestionType.Choice) with { Options = [new(first, "Uno"), new(second, "Dos")] };
        var hidden = Question(StructuredQuestionType.ShortText) with
        {
            VisibleIf = [new(control.FieldId, "in", [first.ToString("D"), second.ToString("D")])],
        };
        var text = Question(StructuredQuestionType.ShortText);
        var version = Version([control, hidden, text]);
        var binding = Binding(version, WhatsAppFlowBuilder.BuildPublishedProfile(version));
        var data = new JsonObject();

        var accepted = WhatsAppFlowPrefillPolicy.Append(binding, version, new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>(),
            [
                new(control.FieldId, Choices: [new(first, "Uno")]),
                new(hidden.FieldId, Text: "Oculto"),
                new(text.FieldId, Text: "Visible"),
            ], "es-AR", data);

        Assert.Equal(text.FieldId, Assert.Single(accepted).FieldId);
        Assert.Equal("Visible", data["prefill_FORM"]![WhatsAppFlowBuilder.FieldKey(text.FieldId)]!.GetValue<string>());
    }

    [Fact]
    public void An_unoffered_catalog_value_cannot_be_prefilled_and_a_simple_r13_response_is_readable()
    {
        var question = Question(StructuredQuestionType.Choice) with { CatalogId = Guid.NewGuid() };
        var text = Question(StructuredQuestionType.ShortText) with { MaxLength = 30 };
        var number = Question(StructuredQuestionType.Number) with { Decimals = 3 };
        var version = Version([question, text, number]);
        var built = WhatsAppFlowBuilder.BuildPublishedProfile(version);
        var binding = Binding(version, built);
        var values = new JsonObject();
        Assert.Empty(WhatsAppFlowPrefillPolicy.Append(binding, version, new Dictionary<Guid, IReadOnlyList<WhatsAppFlowRuntimeOption>>(),
            [new(question.FieldId, Choices: [new(Guid.NewGuid(), "No ofrecida", question.CatalogId)])], "es-AR", values));
        Assert.Empty(values);

        var raw = new JsonObject
        {
            [WhatsAppFlowBuilder.FieldKey(text.FieldId)] = "Respuesta",
            [WhatsAppFlowBuilder.FieldKey(number.FieldId)] = "1,234",
        }.ToJsonString();
        var verified = WhatsAppFlowReplyVerifier.Verify(raw, binding.Profile, binding.FieldMap, "es-AR", offerJson: null);
        Assert.NotNull(verified.Values);
        Assert.Equal("Respuesta", verified.Values.Single(value => value.FieldId == text.FieldId).Text);
        Assert.Equal(1.234m, verified.Values.Single(value => value.FieldId == number.FieldId).Number);
    }

    private static StructuredFormQuestion Question(StructuredQuestionType type) =>
        new(Guid.NewGuid(), type, "Dato", null, false, null, null, null, null, null, null, []);

    private static StructuredFormVersion Version(IReadOnlyList<StructuredFormQuestion> questions) =>
        new(Guid.NewGuid(), Guid.NewGuid(), 1, "SOL", "Solicitud", StructuredFormAudience.Both, "Enviar", questions, [], new string('a', 64));

    private static WhatsAppFlowBindingRow Binding(StructuredFormVersion version, WhatsAppBuiltFlow built) =>
        new(Guid.NewGuid(), Guid.NewGuid(), version.VersionId, "waba", "meta", "Solicitud", WhatsAppFlowPublicationStep.Verify,
            WhatsAppFlowBindingState.Published, built.Profile, built.FlowJsonHash, built.FieldMapJson, null);
}
