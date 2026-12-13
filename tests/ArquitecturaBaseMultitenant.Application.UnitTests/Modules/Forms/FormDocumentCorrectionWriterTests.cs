using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentCorrectionWriterTests
{
    private static readonly DateTime ReviewedAtUtc = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Reviewer = Guid.NewGuid();

    [Fact]
    public void A_changed_answer_keeps_both_values_and_the_human_review_origin()
    {
        var repository = new Corrections();
        var writer = new FormDocumentCorrectionWriter(repository);
        var document = Reviewed();
        var field = Guid.NewGuid();

        writer.Add(document, new(field, Text: "Inicial"), new(field, Text: "Confirmado"));

        var correction = Assert.Single(repository.Rows);
        Assert.Equal(document.Id, correction.DocumentId);
        Assert.Equal(document.DefinitionId, correction.DefinitionId);
        Assert.Equal(field, correction.FieldId);
        Assert.Equal(Reviewer, correction.CorrectedByUserId);
        Assert.Equal(ReviewedAtUtc, correction.CorrectedAtUtc);
        Assert.Contains("Inicial", correction.Proposed);
        Assert.Contains("Confirmado", correction.Confirmed);
        Assert.DoesNotContain("Confirmado", correction.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Unchanged_answers_do_not_make_a_correction()
    {
        var repository = new Corrections();
        var writer = new FormDocumentCorrectionWriter(repository);
        var document = Reviewed();
        var field = Guid.NewGuid();
        var first = new StructuredChosenOption(Guid.NewGuid(), "A");
        var second = new StructuredChosenOption(Guid.NewGuid(), "B");

        writer.Add(document, new(field, Choices: [first, second]),
            new(field, Choices: [second, first with { Label = "Nombre actualizado" }]));
        writer.Add(document, new(field, Number: 1.00m), new(field, Number: 1m));
        writer.Add(document, null, null);

        Assert.Empty(repository.Rows);
    }

    private static FormDocument Reviewed()
    {
        var document = FormDocument.Receive(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), FormDocumentInbox.Internal,
            Guid.NewGuid(), null, ReviewedAtUtc);
        var definition = Guid.NewGuid();
        Assert.True(document.BeginRead("[]", ReviewedAtUtc));
        Assert.True(document.FinishClassified(new string('A', 64), "{}", [definition], null, ReviewedAtUtc));
        var run = document.ChooseReadCandidate(definition, Guid.NewGuid(), ReviewedAtUtc);
        Assert.NotNull(run);
        Assert.True(document.FinishExtracted(run.Value, "{}", ReviewedAtUtc));
        Assert.True(document.MarkConfirmed(Guid.NewGuid(), Reviewer, ReviewedAtUtc).IsSuccess);
        return document;
    }

    private sealed class Corrections : IFormDocumentCorrectionRepository
    {
        internal List<FormDocumentCorrection> Rows { get; } = [];

        public void Add(FormDocumentCorrection correction) => Rows.Add(correction);
    }
}
