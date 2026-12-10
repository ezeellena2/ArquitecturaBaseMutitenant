using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormPublicationLogicTests
{
    [Fact]
    public void A_question_that_moves_into_the_block_uses_its_new_id_in_the_publication_change()
    {
        var original = Question(FormQuestionType.Number, "Cantidad");
        var block = Question(FormQuestionType.Rows, "Productos") with { Rows = new(0, 3) };
        var moved = original with { FieldId = Guid.NewGuid(), RowsOf = block.FieldId };
        var draft = Draft(block, moved);

        var changes = FormPublicationPolicy.BuildChanges(draft, [original]);

        var change = Assert.Single(changes, item => item.Kind == FormPublicationChangeKind.MovedToBlock);
        Assert.Equal(moved.FieldId, change.FieldId);
        Assert.DoesNotContain(changes, item => item.FieldId == original.FieldId);
    }

    [Fact]
    public void Structured_projection_preserves_calculations_visibility_and_catalog_options_inside_block()
    {
        var personal = Question(FormQuestionType.YesNo, "Es persona");
        var city = Question(FormQuestionType.ShortText, "Localidad") with
        {
            VisibleIf = [new(personal.FieldId, "in", ["true"])],
        };
        var block = Question(FormQuestionType.Rows, "Productos") with { Rows = new(0, 3) };
        var product = Question(FormQuestionType.Choice, "Producto") with
        {
            RowsOf = block.FieldId,
            CatalogId = Guid.NewGuid(),
        };
        var total = Question(FormQuestionType.Calculation, "Total") with
        {
            Calculation = new([new(FormFormulaTokenKind.Number, Number: 3)], null, 0),
        };
        var draft = Draft(personal, city, block, product, total);

        var version = FormStructuredVersionBuilder.ToStructuredVersion(Guid.CreateVersion7(), Guid.CreateVersion7(), 1,
            "PED", "Pedido", draft, "hash");

        Assert.Equal(personal.FieldId, Assert.Single(version.Questions[1].VisibleIf!).FieldId);
        Assert.Equal(new StructuredFormRowsRange(0, 3), version.Questions[2].Rows);
        Assert.Equal(block.FieldId, version.Questions[3].RowsOf);
        Assert.Equal(product.CatalogId, version.Questions[3].CatalogId);
        Assert.Equal(StructuredQuestionType.Calculation, version.Questions[4].Type);
        Assert.Equal(3m, Assert.Single(version.Questions[4].Calculation!.Tokens).Number);
    }

    private static FormDraft Draft(params FormDraftQuestion[] questions) =>
        new(FormDraft.CurrentFormat, FormAudience.Both, "Enviar", questions, []);

    private static FormDraftQuestion Question(FormQuestionType type, string label) =>
        new(Guid.CreateVersion7(), type, label, null, false, null, null, null, null, null, null, []);
}
