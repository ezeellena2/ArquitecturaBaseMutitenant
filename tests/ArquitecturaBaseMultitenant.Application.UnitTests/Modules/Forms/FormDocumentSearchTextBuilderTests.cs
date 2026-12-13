using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentSearchTextBuilderTests
{
    [Fact]
    public void An_unclassified_document_indexes_only_authorized_tokens()
    {
        var reading = new StructuredDocumentClassification([], "lectura privada", "tema privado")
        {
            SearchValues = [new(StructuredDocumentSearchKind.Amount, "-1234.50"), new(StructuredDocumentSearchKind.TaxId, "20-12345678-0"),
                new(StructuredDocumentSearchKind.Operation, "OP-225"), new(StructuredDocumentSearchKind.Operation, "frase con datos privados")],
        };
        var search = FormDocumentSearchTextBuilder.FromClassification(null, reading);

        Assert.Contains("-1.234,5", search, StringComparison.Ordinal);
        Assert.Contains("-1234.5", search, StringComparison.Ordinal);
        Assert.Contains("20123456780", search, StringComparison.Ordinal);
        Assert.Contains("20-12345678-0", search, StringComparison.Ordinal);
        Assert.Contains("OP-225", search, StringComparison.Ordinal);
        Assert.DoesNotContain("privada", search, StringComparison.Ordinal);
        Assert.DoesNotContain("privados", search, StringComparison.Ordinal);
    }
}
