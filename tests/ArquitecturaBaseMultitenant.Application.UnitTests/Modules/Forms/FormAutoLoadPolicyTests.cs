using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormAutoLoadPolicyTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Fact]
    public void A_minimum_for_rows_or_two_files_requires_a_human()
    {
        var field = Question(FormQuestionType.ShortText);
        var original = Question(FormQuestionType.Document) with { MinFiles = 1, MaxFiles = 1 };
        var rows = Question(FormQuestionType.Rows) with { Rows = new(1, 5) };
        var reading = new FormReading("Acta", false, [new(field.FieldId, "Acta", [], null)], [], original.FieldId);

        Assert.True(FormAutoLoadPolicy.CanEnable(reading, [field, original]));
        Assert.False(FormAutoLoadPolicy.CanEnable(reading, [field, original, rows]));
        Assert.False(FormAutoLoadPolicy.CanEnable(reading, [field, original with { MinFiles = 2, MaxFiles = 2 }]));
        Assert.False(FormAutoLoadPolicy.CanEnable(reading, [field, original, Question(FormQuestionType.Location)]));
    }

    [Theory]
    [InlineData(FormFixedValidationStatus.Valid, true)]
    [InlineData(FormFixedValidationStatus.Review, false)]
    [InlineData(FormFixedValidationStatus.Unread, false)]
    public void Only_a_valid_required_value_qualifies(FormFixedValidationStatus status, bool expected)
    {
        var field = Question(FormQuestionType.Number);
        var reading = new FormReading("Factura", false, [new(field.FieldId, "Importe", [FormFixedValidation.Amount], null)], [], null);
        var now = new DateTime(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);
        var definition = Guid.NewGuid();
        var document = FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal, Guid.NewGuid(), null, now);
        Assert.True(document.BeginRead("[]", now));
        Assert.True(document.FinishClassified(new string('a', 64), "{}", [definition], null, now));
        var operation = Assert.IsType<Guid>(document.ChooseReadCandidate(definition, Guid.NewGuid(), now));
        var value = new FormDocumentCheckedValue(field.FieldId, status, new(field.FieldId, Number: 100m));
        Assert.True(document.FinishExtracted(operation, JsonSerializer.Serialize(new[] { value }, Json), now));
        Assert.Equal(expected, FormAutoLoadPolicy.HasValidProposal(document, reading, [field]));
    }

    [Theory]
    [InlineData(0, false, false)]
    [InlineData(19, false, false)]
    [InlineData(20, true, false)]
    [InlineData(20, false, true)]
    public void History_must_contain_twenty_manual_confirmations_without_corrections(int length, bool corrected, bool expected)
    {
        var history = new bool[length];
        if (corrected) history[^1] = true;
        Assert.Equal(expected, FormAutoLoadPolicy.HasCleanHistory(history));
    }

    private static FormDraftQuestion Question(FormQuestionType kind) =>
        new(Guid.NewGuid(), kind, "Pregunta", null, true, null, null, null, null, null, null, []);
}
