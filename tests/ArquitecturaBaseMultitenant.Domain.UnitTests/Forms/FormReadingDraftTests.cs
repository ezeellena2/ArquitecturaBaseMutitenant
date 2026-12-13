using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormReadingDraftTests
{
    [Fact]
    public void Draft_and_version_keep_reading_by_field_identity_and_legacy_reading_stays_absent()
    {
        var original = FormDefinition.Create("Comprobante", "CMP", FormAudience.Customers, "Registrar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cuenta", null, true, 64, null, null, null, null, null, [])], []).Value;
        var draft = original.ReadDraft();
        var oldHash = original.ComputeContentHash();
        Assert.Null(FormDraft.FromJson(draft.ToJson()).Reading);
        Assert.DoesNotContain("reading", draft.ToJson(), StringComparison.OrdinalIgnoreCase);

        var account = draft.Questions[0].FieldId;
        var reading = new FormReading("Comprobante de transferencia", false,
            [new FormReadingField(account, "Cuenta destino", [FormFixedValidation.CbuCvu], null)], [account], null);
        var copy = FormDefinition.CreateCopy(original.Name, original.Prefix, draft with { Reading = reading }).Value;
        var copyReading = Assert.IsType<FormReading>(FormDraft.FromJson(copy.Draft).Reading);
        var sealedVersion = FormVersion.Seal(copy, 1, Guid.NewGuid(), new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc)).Value;
        Assert.Equal(reading.ToJson(), copyReading.ToJson());
        Assert.Equal(reading.ToJson(), sealedVersion.ReadReading()?.ToJson());
        Assert.NotEqual(oldHash, sealedVersion.ContentHash);

        Assert.True(copy.SetAutoLoad(true));
        Assert.False(copy.SetAutoLoad(true));
        Assert.Equal(sealedVersion.ContentHash, copy.ComputeContentHash());
        Assert.Null(FormDefinition.CreateCopy(copy.Name, "CMP2", copy.ReadDraft()).Value.AutoLoad);
    }

    [Fact]
    public void A_locked_bank_validation_cannot_be_removed_by_a_draft_editor()
    {
        var form = FormDefinition.Create("Comprobante", "CMP", FormAudience.Customers, "Registrar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cuenta", null, true, 64, null, null, null, null, null, [])], []).Value;
        var draft = form.ReadDraft();
        var account = draft.Questions[0].FieldId;
        var field = new FormReadingField(account, "Cuenta destino", [FormFixedValidation.CbuCvu], null)
        {
            LockedValidations = [FormFixedValidation.CbuCvu],
        };
        var previous = new FormReading("Comprobante de transferencia", false, [field], [], null);
        var changed = previous with { Fields = [field with { Validations = [], LockedValidations = null }] };

        Assert.Equal(FormDraftErrors.ReadingInvalidCode, FormReadingPolicy.Validate(changed, draft, previous).Error.Code);
        var kept = FormReadingPolicy.Validate(previous, draft, previous).Value;
        Assert.Equal([FormFixedValidation.CbuCvu], kept.Fields[0].LockedValidations);
    }

    [Fact]
    public void A_reading_mapping_in_the_first_save_uses_the_emitted_field_id()
    {
        var definition = FormDefinition.Create("Comprobante", "CMP", FormAudience.Customers, "Registrar", [], []).Value;
        var localId = Guid.NewGuid();
        var question = new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Cuenta", null, true, 64, null, null,
            null, null, null, [], ClientFieldId: localId);
        var reading = new FormReading("Comprobante de transferencia", false,
            [new FormReadingField(localId, "Cuenta destino", [FormFixedValidation.CbuCvu], null)], [localId], null);

        var saved = definition.SaveDraft("Comprobante", "CMP", FormAudience.Customers, "Registrar", [question], [], false,
            readingSupplied: true, reading: reading).Value.Draft;
        var stored = Assert.IsType<FormReading>(saved.Reading);
        var fieldId = Assert.Single(saved.Questions).FieldId;
        Assert.NotEqual(localId, fieldId);
        Assert.Equal(fieldId, Assert.Single(stored.Fields).FieldId);
        Assert.Equal(fieldId, Assert.Single(stored.DuplicateFieldIds));
    }

    [Theory]
    [InlineData(StructuredChatPrefillData.LocationAddress)]
    [InlineData(StructuredChatPrefillData.ContactName)]
    [InlineData(StructuredChatPrefillData.ContactPhone)]
    public void Chat_data_can_only_default_plain_text_questions(string data)
    {
        var form = FormDefinition.Create("Remito", "REM", FormAudience.Customers, "Registrar",
            [new FormDraftQuestionInput(null, FormQuestionType.ShortText, "Dato", null, true, 64, null, null, null, null, null, [])], []).Value;
        var draft = form.ReadDraft();
        var question = Assert.Single(draft.Questions);
        var field = new FormReadingField(question.FieldId, data, [], null);
        var reading = new FormReading("Remito de entrega", false, [field], [question.FieldId], null);

        Assert.Equal(data, Assert.Single(FormReadingPolicy.Validate(reading, draft).Value.Fields).Data);
        Assert.True(FormReadingPolicy.Validate(reading with { Fields = [field with { Validations = [FormFixedValidation.TaxId] }] }, draft).IsFailure);

        var retyped = question with { Type = FormQuestionType.Number };
        Assert.True(FormReadingPolicy.Validate(reading, draft with { Questions = [retyped] }).IsFailure);
        var updated = Assert.IsType<FormReading>(FormReadingPolicy.KeepForExistingFields(reading, [retyped]));
        Assert.Empty(updated.Fields);
        Assert.Empty(updated.DuplicateFieldIds);
    }
}
