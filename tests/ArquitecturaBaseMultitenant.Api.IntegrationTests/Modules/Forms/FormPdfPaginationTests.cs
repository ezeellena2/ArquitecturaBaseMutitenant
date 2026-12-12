using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormPdfPaginationTests
{
    [Fact]
    public async Task A_long_table_repeats_its_heading_on_every_page()
    {
        var ct = TestContext.Current.CancellationToken;
        var design = FormPdfDesignPolicy.Default("A", []);
        var rows = Enumerable.Range(0, 150).Select(_ => (IReadOnlyList<string>)["1", "Z"]).ToArray();
        var table = new FormPdfTable(["N", "ENCABEZADOPAGINA"], rows);
        var content = new FormPdfContent("A", null, design, null, [new(null, [new("B", [], table)])], null);

        await using var output = new FormPdfRenderer().Render(content, ct);
        using var pdf = PdfReader.Open(output, PdfDocumentOpenMode.Import);

        Assert.True(pdf.PageCount >= 3);
        // El encabezado es el único texto largo. Se compara su representación bajo la fuente incrustada en todas las páginas.
        var heading = TextRuns(pdf.Pages[0]).MaxBy(run => run.Length);
        Assert.NotNull(heading);
        Assert.True(heading.Length > 12);
        for (var index = 1; index < pdf.PageCount; index++)
            Assert.Contains(heading, TextRuns(pdf.Pages[index]));
    }

    private static IEnumerable<string> TextRuns(PdfPage page) =>
        ContentReader.ReadContent(page).OfType<COperator>().Where(operation => operation.OpCode.Name is "Tj" or "TJ")
            .Select(operation => operation.Operands.ToString()).OfType<string>();
}
