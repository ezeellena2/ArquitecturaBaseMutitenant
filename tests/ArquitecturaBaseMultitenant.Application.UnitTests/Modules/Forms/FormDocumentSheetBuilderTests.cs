using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentSheetBuilderTests
{
    [Fact]
    public void A_typed_spreadsheet_number_uses_its_value_and_keeps_the_sign()
    {
        var question = new StructuredDocumentQuestion(Guid.NewGuid(), StructuredQuestionType.Number, "Importe", "Monto");
        var read = FormDocumentSheetBuilder.ReadCell(question, new FormCatalogCell("$ -1.200,80", Number: -1200.80m));

        Assert.NotNull(read);
        Assert.Equal(-1200.80m, read.Value.Number);
        Assert.Null(FormDocumentSheetBuilder.ReadCell(question, new FormCatalogCell("ciento diez")));
    }
}
