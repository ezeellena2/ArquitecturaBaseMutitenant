using System.Text;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using PdfSharp.Pdf;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class FormDocumentTextExtractorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Pdf_reports_the_page_limit_before_it_can_be_read()
    {
        using var pdf = new PdfDocument();
        pdf.AddPage();
        pdf.AddPage();
        await using var stream = new MemoryStream();
        pdf.Save(stream, closeStream: false);
        stream.Position = 0;
        var result = await new FormDocumentTextExtractor(new Spreadsheet(), PdfInspectionTestFactory.CreateReader())
            .PrepareAsync(stream, FileMediaTypes.Pdf, true, 1, Ct);

        Assert.Equal(2, result.PageCount);
        Assert.Equal(FormDocumentUnreadReason.TooManyPages, result.UnreadReason);
    }

    [Theory]
    [InlineData(WordprocessingDocumentType.Document, true)]
    [InlineData(WordprocessingDocumentType.MacroEnabledDocument, false)]
    public async Task Word_extracts_paragraphs_only_for_a_docx_document(WordprocessingDocumentType type, bool readable)
    {
        using var stream = new MemoryStream();
        using (var word = WordprocessingDocument.Create(stream, type))
        {
            var part = word.AddMainDocumentPart();
            part.Document = new Document(new Body(new Paragraph(new Run(new Text("Importe"))), new Paragraph(new Run(new Text("1234")))));
        }
        stream.Position = 0;
        var result = await new FormDocumentTextExtractor(new Spreadsheet(), PdfInspectionTestFactory.CreateReader())
            .PrepareAsync(stream, FileMediaTypes.WordOpenXml, true, 10, Ct);

        Assert.Equal(readable ? "Importe\n1234" : null, result.Text);
        Assert.Equal(readable ? null : FormDocumentUnreadReason.Unreadable, result.UnreadReason);
    }

    [Fact]
    public async Task Csv_is_read_only_for_the_home_chat()
    {
        var sheet = new Spreadsheet();
        var extractor = new FormDocumentTextExtractor(sheet, PdfInspectionTestFactory.CreateReader());
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Importe\n1234"));

        var channel = await extractor.PrepareAsync(stream, FileMediaTypes.PlainText, true, 10, Ct);
        Assert.Equal(FormDocumentUnreadReason.Unreadable, channel.UnreadReason);
        Assert.Null(sheet.Name);

        var home = await extractor.PrepareAsync(stream, FileMediaTypes.PlainText, false, 10, Ct);
        Assert.Null(home.UnreadReason);
        Assert.NotNull(home.Sheet);
        Assert.Equal("document.csv", sheet.Name);
    }

    private sealed class Spreadsheet : IFormCatalogSpreadsheet
    {
        public string? Name { get; private set; }

        public Task<FormCatalogSheetRead> ReadAsync(string? fileName, Stream content, FormCatalogFileLimits limits, CancellationToken ct)
        {
            Name = fileName;
            return Task.FromResult(new FormCatalogSheetRead(FormCatalogSheetStatus.Read, null, ["Importe"],
                [new(2, [new FormCatalogCell(null, 1234m)])]));
        }

        public Task<byte[]> WriteAsync(FormCatalogSheetLayout layout, IAsyncEnumerable<IReadOnlyList<FormCatalogCell>> rows,
            CancellationToken ct) => throw new NotSupportedException();
    }
}
