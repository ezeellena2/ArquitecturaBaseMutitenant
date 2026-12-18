using System.Globalization;
using System.Text;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.ReferenceData;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using PdfSharp.Pdf;
using WordDocument = DocumentFormat.OpenXml.Wordprocessing.Document;
using WordBody = DocumentFormat.OpenXml.Wordprocessing.Body;
using WordParagraph = DocumentFormat.OpenXml.Wordprocessing.Paragraph;
using WordRun = DocumentFormat.OpenXml.Wordprocessing.Run;
using WordText = DocumentFormat.OpenXml.Wordprocessing.Text;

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
            part.Document = new WordDocument(new WordBody(
                new WordParagraph(new WordRun(new WordText("Importe"))),
                new WordParagraph(new WordRun(new WordText("1234")))));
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

    [Fact]
    public async Task Excel_table_totals_row_is_excluded_with_or_without_side_annotation_and_proposals_keep_two_operations_totalling_300()
    {
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());

        foreach (var sideNote in new (string Header, string Note)?[] { null, ("Observaciones", "Revisado") })
        {
            using var buffer = BuildPaymentsWorkbook([("Cobro A", 100m), ("Cobro B", 200m)], includeTableTotal: true,
                totalsSideAnnotation: sideNote);
            using (var check = new XLWorkbook(buffer))
            {
                Assert.True(check.Worksheet(1).Tables.Single().ShowTotalsRow);
                Assert.True(check.Worksheet(1).Cell(4, 2).HasFormula);
                Assert.Equal(300d, check.Worksheet(1).Cell(4, 2).CachedValue.GetNumber());
                if (sideNote is { } expectedNote)
                    Assert.Equal(expectedNote.Note, check.Worksheet(1).Cell(4, 3).GetString());
            }

            buffer.Position = 0;
            var prepared = await extractor.PrepareAsync(buffer, FileMediaTypes.ExcelOpenXml, true, 10, Ct);

            Assert.Null(prepared.UnreadReason);
            Assert.NotNull(prepared.Sheet);
            Assert.Equal([2, 3], prepared.Sheet.Rows.Select(row => row.Number).ToArray());
            Assert.Equal([100m, 200m], prepared.Sheet.Rows.Select(row => row.Cells[1].Number ?? 0m).ToArray());
            Assert.Equal(300m, prepared.Sheet.Rows.Sum(row => row.Cells[1].Number ?? 0m));

            var proposals = await BuildAmountProposalsAsync(prepared.Sheet, "Importe");
            Assert.Equal([2, 3], proposals.Select(row => row.SourceRow).ToArray());
            Assert.All(proposals, row => Assert.Equal(FormFixedValidationStatus.Valid, Assert.Single(row.Values).Status));
            Assert.Equal([100m, 200m], proposals.Select(row => Assert.Single(row.Values).Value!.Number!.Value).ToArray());
            Assert.Equal(300m, proposals.Sum(row => Assert.Single(row.Values).Value!.Number!.Value));
        }
    }

    [Fact]
    public async Task Excel_row_limit_accepts_fifty_operations_plus_table_total_even_with_side_note_and_rejects_fifty_one_real_operations()
    {
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());
        var fiftyAmounts = Enumerable.Range(1, 50).Select(index => ($"Cobro {index}", index * 100m)).ToArray();

        foreach (var sideNote in new (string Header, string Note)?[] { null, ("Observaciones", "Revisado") })
        {
            using var fiftyPlusTotal = BuildPaymentsWorkbook(fiftyAmounts, includeTableTotal: true, totalsSideAnnotation: sideNote);
            var accepted = await extractor.PrepareAsync(fiftyPlusTotal, FileMediaTypes.ExcelOpenXml, true, 10, Ct);

            Assert.Null(accepted.UnreadReason);
            Assert.False(accepted.SpreadsheetRowsExceeded);
            Assert.NotNull(accepted.Sheet);
            Assert.Equal(50, accepted.Sheet.Rows.Count);
            Assert.Equal(Enumerable.Range(2, 50), accepted.Sheet.Rows.Select(row => row.Number));
            Assert.Equal(fiftyAmounts.Sum(item => item.Item2), accepted.Sheet.Rows.Sum(row => row.Cells[1].Number ?? 0m));
        }

        var fiftyOneAmounts = Enumerable.Range(1, 51).Select(index => ($"Cobro {index}", index * 100m)).ToArray();
        foreach (var (withTotal, sideNote) in new (bool, (string, string)?)[]
                 {
                     (false, null),
                     (true, null),
                     (true, ("Observaciones", "Revisado")),
                 })
        {
            using var overLimit = BuildPaymentsWorkbook(fiftyOneAmounts, includeTableTotal: withTotal, totalsSideAnnotation: sideNote);
            var rejected = await extractor.PrepareAsync(overLimit, FileMediaTypes.ExcelOpenXml, true, 10, Ct);

            Assert.Equal(FormDocumentUnreadReason.Unreadable, rejected.UnreadReason);
            Assert.True(rejected.SpreadsheetRowsExceeded);
            Assert.Null(rejected.Sheet);
        }
    }

    [Fact]
    public async Task Numeric_annotation_next_to_a_declared_total_does_not_count_as_operation_51()
    {
        var payments = Enumerable.Range(1, 50).Select(i => ($"Cobro {i}", 100m)).ToArray();
        using var workbook = BuildPaymentsWorkbook(payments, includeTableTotal: true, numericAnnotation: 1);
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());
        var result = await extractor.PrepareAsync(workbook, FileMediaTypes.ExcelOpenXml, true, 10, Ct);

        Assert.False(result.SpreadsheetRowsExceeded);
        Assert.NotNull(result.Sheet);
        var rows = await BuildAmountProposalsAsync(result.Sheet, "Importe");
        Assert.Equal(Enumerable.Range(2, 50), rows.Select(row => row.SourceRow));
    }

    [Fact]
    public Task Separate_vertical_references_require_review() =>
        AssertFormulaAsync("SUM(B2,B3)", FormFixedValidationStatus.Review);

    [Fact]
    public Task Rounded_vertical_sum_requires_review() =>
        AssertFormulaAsync("ROUND(SUM(B2:B3),2)", FormFixedValidationStatus.Review);

    [Fact]
    public Task Absolute_and_mixed_vertical_references_require_review() =>
        AssertFormulaAsync("SUM($B$2, B$3)", FormFixedValidationStatus.Review);

    [Fact]
    public Task Horizontal_sum_remains_a_valid_payment() =>
        AssertFormulaAsync("SUM(A4,C4)", FormFixedValidationStatus.Valid);

    [Fact]
    public Task Rounding_one_amount_remains_a_valid_payment() =>
        AssertFormulaAsync("ROUND(B3,2)", FormFixedValidationStatus.Valid);

    [Fact]
    public Task Adding_a_constant_remains_a_valid_payment() =>
        AssertFormulaAsync("SUM(B2,25)", FormFixedValidationStatus.Valid);

    private static async Task AssertFormulaAsync(string formula, FormFixedValidationStatus expected)
    {
        using var workbook = BuildPaymentsWorkbook([("Cobro A", 100m), ("Cobro B", 200m)], includeTableTotal: false,
            manualFormulaRow: ("Total", formula, 300m));
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());
        var prepared = await extractor.PrepareAsync(workbook, FileMediaTypes.ExcelOpenXml, true, 10, Ct);

        Assert.NotNull(prepared.Sheet);
        var rows = await BuildAmountProposalsAsync(prepared.Sheet, "Importe");
        Assert.Equal([2, 3, 4], rows.Select(row => row.SourceRow).ToArray());
        var values = rows.Select(row => Assert.Single(row.Values)).ToArray();
        Assert.Equal([100m, 200m, 300m], values.Select(item => item.Value!.Number!.Value).ToArray());
        Assert.Equal([FormFixedValidationStatus.Valid, FormFixedValidationStatus.Valid, expected],
            values.Select(item => item.Status).ToArray());
    }

    [Fact]
    public Task Blank_total_does_not_create_an_unread_amount_or_hide_the_adjacent_table() =>
        AssertAdjacentTablesAsync(blankTotal: true);

    [Fact]
    public Task Numeric_total_does_not_create_a_payment_or_hide_the_adjacent_table() =>
        AssertAdjacentTablesAsync(blankTotal: false);

    private static async Task AssertAdjacentTablesAsync(bool blankTotal)
    {
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());
        using var workbook = BuildSideBySideTablesWorkbook(blankTotal);

        var prepared = await extractor.PrepareAsync(workbook, FileMediaTypes.ExcelOpenXml, true, 10, Ct);
        Assert.Null(prepared.UnreadReason);
        Assert.NotNull(prepared.Sheet);
        Assert.Equal([2, 3, 4], prepared.Sheet.Rows.Select(row => row.Number).ToArray());
        Assert.Equal(blankTotal, prepared.Sheet.Rows[2].Cells[1].IsBlank);

        var leftProposals = await BuildAmountProposalsAsync(prepared.Sheet, "Importe");
        Assert.Equal([2, 3], leftProposals.Select(row => row.SourceRow).ToArray());
        Assert.Equal([100m, 200m], leftProposals.Select(row => Assert.Single(row.Values).Value!.Number!.Value).ToArray());
        Assert.Equal(300m, leftProposals.Sum(row => Assert.Single(row.Values).Value!.Number!.Value));

        var rightProposals = await BuildAmountProposalsAsync(prepared.Sheet, "Monto");
        Assert.Equal([2, 3, 4], rightProposals.Select(row => row.SourceRow).ToArray());
        Assert.Equal([40m, 50m, 60m], rightProposals.Select(row => Assert.Single(row.Values).Value!.Number!.Value).ToArray());
        Assert.Equal(150m, rightProposals.Sum(row => Assert.Single(row.Values).Value!.Number!.Value));
    }

    [Fact]
    public async Task Excel_without_declared_totals_row_marks_ambiguous_vertical_sum_for_review_and_preserves_legitimate_rows_csv_and_catalogs()
    {
        var extractor = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());

        // Sin fila de totales declarada por Excel: conserva las tres filas y marca la suma vertical ambigua para revisión humana.
        using (var withoutTableTotal = BuildPaymentsWorkbook([("Cobro A", 100m), ("Cobro B", 200m)], includeTableTotal: false,
                   manualFormulaRow: ("Total", "SUM(B2:B3)", 300m)))
        {
            var read = await extractor.PrepareAsync(withoutTableTotal, FileMediaTypes.ExcelOpenXml, true, 10, Ct);
            Assert.NotNull(read.Sheet);
            Assert.Equal([2, 3, 4], read.Sheet.Rows.Select(row => row.Number).ToArray());
            Assert.Equal([100m, 200m, 300m], read.Sheet.Rows.Select(row => row.Cells[1].Number ?? 0m).ToArray());

            var proposals = await BuildAmountProposalsAsync(read.Sheet, "Importe");
            Assert.Equal(new[] { 2, 3, 4 }, proposals.Select(row => row.SourceRow).ToArray());
            Assert.Equal(
                new[] { FormFixedValidationStatus.Valid, FormFixedValidationStatus.Valid, FormFixedValidationStatus.Review },
                proposals.Select(row => Assert.Single(row.Values).Status).ToArray());
            Assert.Equal(new[] { 100m, 200m, 300m }, proposals.Select(row => Assert.Single(row.Values).Value!.Number!.Value).ToArray());
        }

        // Operación válida de nombre "Total" dentro de una tabla con totales y otra operación con fórmula horizontal/aritmética debajo.
        using (var legitimateNamedTotal = BuildPaymentsWorkbook([("Cobro A", 100m), ("Total", 200m)], includeTableTotal: true,
                   trailingRowAfterBlank: ("Ajuste", "25+25", 50m)))
        {
            var read = await extractor.PrepareAsync(legitimateNamedTotal, FileMediaTypes.ExcelOpenXml, true, 10, Ct);
            Assert.NotNull(read.Sheet);
            Assert.Equal([2, 3, 6], read.Sheet.Rows.Select(row => row.Number).ToArray());
            Assert.Equal(["Cobro A", "Total", "Ajuste"], read.Sheet.Rows.Select(row => row.Cells[0].Text).ToArray());
            Assert.Equal([100m, 200m, 50m], read.Sheet.Rows.Select(row => row.Cells[1].Number ?? 0m).ToArray());

            var proposals = await BuildAmountProposalsAsync(read.Sheet, "Importe");
            Assert.Equal([2, 3, 6], proposals.Select(row => row.SourceRow).ToArray());
            Assert.All(proposals, row => Assert.Equal(FormFixedValidationStatus.Valid, Assert.Single(row.Values).Status));
        }

        // Libro que solo contiene encabezado y fila de totales declarada sin operaciones reales.
        using (var onlyTotalsRow = BuildTotalsOnlyWorkbook())
        {
            var empty = await extractor.PrepareAsync(onlyTotalsRow, FileMediaTypes.ExcelOpenXml, true, 10, Ct);
            Assert.Equal(FormDocumentUnreadReason.Unreadable, empty.UnreadReason);
            Assert.False(empty.SpreadsheetRowsExceeded);
            Assert.Null(empty.Sheet);
        }

        // CSV en el chat de inicio conserva todas las filas.
        using (var csv = new MemoryStream(Encoding.UTF8.GetBytes("Concepto,Importe\nCobro A,100\nTotal,200\n")))
        {
            var homeCsv = await extractor.PrepareAsync(csv, FileMediaTypes.PlainText, false, 10, Ct);
            Assert.NotNull(homeCsv.Sheet);
            Assert.Equal(["100", "200"], homeCsv.Sheet.Rows.Select(row => row.Cells[1].Text).ToArray());
        }

        // Uso compartido con Catálogos: FormCatalogFileResolver conserva las filas leídas de la hoja.
        using (var catalogStream = BuildCatalogWorkbookWithTotals())
        {
            var catalog = await new FormCatalogFileResolver(new FormCatalogSpreadsheet(), new JsonReferenceDataCatalog())
                .ResolveAsync("catalogo.xlsx", catalogStream, FormCatalogValueType.Text, [], Ct);
            Assert.True(catalog.IsSuccess);
            Assert.Equal(["A", "B", "Total"], catalog.Value.Rows.Select(row => row.Code).ToArray());
        }
    }

    private static async Task<FormDocumentSheetValueRow[]> BuildAmountProposalsAsync(FormCatalogSheetRead sheet, string headerName)
    {
        var definitionId = Guid.CreateVersion7();
        var amountFieldId = Guid.CreateVersion7();
        var columnIndex = -1;
        for (var index = 0; index < sheet.Headers.Count; index++)
        {
            if (string.Equals(sheet.Headers[index], headerName, StringComparison.OrdinalIgnoreCase))
            {
                columnIndex = index;
                break;
            }
        }
        Assert.True(columnIndex >= 0);
        var model = new StructuredDocumentCandidate(definitionId, Guid.CreateVersion7(), "Cobranzas", "Cobros",
            [new(amountFieldId, StructuredQuestionType.Number, headerName, "Importe del cobro")]);
        var reading = new FormReading("Cobros", false,
            [new(amountFieldId, "Importe del cobro", [FormFixedValidation.Amount], null)], [amountFieldId], null);
        var candidate = new FormDocumentCandidate(model, reading, AppOnly: false, PublishedWithoutNumber: false);
        var map = new StructuredDocumentSheetMap(definitionId, [new StructuredDocumentColumn(amountFieldId, columnIndex)]);
        var builder = new FormDocumentSheetBuilder(new FormDocumentValuePolicy(new FormBankEntityResolver(new EmptyBankReader())));
        var rows = await builder.BuildAsync(sheet, candidate, map, Ct);
        return [.. rows];
    }

    private static MemoryStream BuildPaymentsWorkbook(
        (string Concept, decimal Amount)[] rows,
        bool includeTableTotal,
        (string Header, string Note)? totalsSideAnnotation = null,
        (string Concept, string Formula, decimal CachedAmount)? manualFormulaRow = null,
        (string Concept, string Formula, decimal CachedAmount)? trailingRowAfterBlank = null,
        int? numericAnnotation = null)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Cobros");
        sheet.Cell(1, 1).Value = "Concepto";
        sheet.Cell(1, 2).Value = "Importe";
        for (var index = 0; index < rows.Length; index++)
        {
            sheet.Cell(index + 2, 1).Value = rows[index].Concept;
            sheet.Cell(index + 2, 2).Value = rows[index].Amount;
        }

        if (includeTableTotal)
        {
            var table = sheet.Range(1, 1, rows.Length + 1, 2).CreateTable("Pagos");
            table.ShowTotalsRow = true;
            table.Field("Concepto").TotalsRowLabel = "Total";
            table.Field("Importe").TotalsRowFunction = XLTotalsRowFunction.Sum;
        }

        if (totalsSideAnnotation is { } side)
        {
            sheet.Cell(1, 3).Value = side.Header;
            sheet.Cell(rows.Length + 2, 3).Value = side.Note;
        }

        var extraPatches = new List<(string CellReference, string Formula, decimal Value)>();
        if (numericAnnotation is { } note)
        {
            sheet.Cell(1, 3).Value = "Observaciones";
            sheet.Cell(rows.Length + 2, 3).Value = note;
        }
        if (includeTableTotal)
            extraPatches.Add(($"B{rows.Length + 2}", $"SUM(B2:B{rows.Length + 1})", rows.Sum(item => item.Amount)));

        if (manualFormulaRow is { } manual)
        {
            var rowNumber = rows.Length + 2;
            sheet.Cell(rowNumber, 1).Value = manual.Concept;
            sheet.Cell(rowNumber, 2).Value = manual.CachedAmount;
            extraPatches.Add(($"B{rowNumber}", manual.Formula, manual.CachedAmount));
        }

        if (trailingRowAfterBlank is { } trailing)
        {
            var rowNumber = rows.Length + (includeTableTotal ? 4 : 3);
            sheet.Cell(rowNumber, 1).Value = trailing.Concept;
            sheet.Cell(rowNumber, 2).Value = trailing.CachedAmount;
            extraPatches.Add(($"B{rowNumber}", trailing.Formula, trailing.CachedAmount));
        }

        var buffer = new MemoryStream();
        book.SaveAs(buffer);
        foreach (var (cellReference, formula, value) in extraPatches)
            SetCachedFormula(buffer, cellReference, formula, value);
        buffer.Position = 0;
        return buffer;
    }

    private static MemoryStream BuildSideBySideTablesWorkbook(bool blankTotal)
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Cobros");
        sheet.Cell(1, 1).Value = "Concepto";
        sheet.Cell(1, 2).Value = "Importe";
        sheet.Cell(2, 1).Value = "Cobro A";
        sheet.Cell(2, 2).Value = 100m;
        sheet.Cell(3, 1).Value = "Cobro B";
        sheet.Cell(3, 2).Value = 200m;
        var left = sheet.Range(1, 1, 3, 2).CreateTable("Pagos");
        left.ShowTotalsRow = true;
        left.Field("Concepto").TotalsRowLabel = "Total";
        if (!blankTotal) left.Field("Importe").TotalsRowFunction = XLTotalsRowFunction.Sum;

        sheet.Cell(1, 4).Value = "Detalle";
        sheet.Cell(1, 5).Value = "Monto";
        sheet.Cell(2, 4).Value = "Extra 1";
        sheet.Cell(2, 5).Value = 40m;
        sheet.Cell(3, 4).Value = "Extra 2";
        sheet.Cell(3, 5).Value = 50m;
        sheet.Cell(4, 4).Value = "Extra 3";
        sheet.Cell(4, 5).Value = 60m;
        var right = sheet.Range(1, 4, 4, 5).CreateTable("Otros");
        right.ShowTotalsRow = true;
        right.Field("Detalle").TotalsRowLabel = "Total";
        right.Field("Monto").TotalsRowFunction = XLTotalsRowFunction.Sum;

        var buffer = new MemoryStream();
        book.SaveAs(buffer);
        if (!blankTotal) SetCachedFormula(buffer, "B4", "SUM(B2:B3)", 300m);
        SetCachedFormula(buffer, "E5", "SUM(E2:E4)", 150m);
        buffer.Position = 0;
        return buffer;
    }

    private static MemoryStream BuildTotalsOnlyWorkbook()
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Cobros");
        sheet.Cell(1, 1).Value = "Concepto";
        sheet.Cell(1, 2).Value = "Importe";
        var table = sheet.Range(1, 1, 2, 2).CreateTable("Pagos");
        table.ShowTotalsRow = true;
        table.Field("Concepto").TotalsRowLabel = "Total";
        table.Field("Importe").TotalsRowFunction = XLTotalsRowFunction.Sum;
        var buffer = new MemoryStream();
        book.SaveAs(buffer);
        SetCachedFormula(buffer, "B3", "SUM(B2:B2)", 0m);
        buffer.Position = 0;
        return buffer;
    }

    private static MemoryStream BuildCatalogWorkbookWithTotals()
    {
        using var book = new XLWorkbook();
        var sheet = book.AddWorksheet("Opciones");
        sheet.Cell(1, 1).Value = "Código";
        sheet.Cell(1, 2).Value = "Texto";
        sheet.Cell(2, 1).Value = "A";
        sheet.Cell(2, 2).Value = "Uno";
        sheet.Cell(3, 1).Value = "B";
        sheet.Cell(3, 2).Value = "Dos";
        var table = sheet.Range(1, 1, 3, 2).CreateTable("Catalogo");
        table.ShowTotalsRow = true;
        table.Field("Código").TotalsRowLabel = "Total";
        table.Field("Texto").TotalsRowLabel = "2";
        var buffer = new MemoryStream();
        book.SaveAs(buffer);
        buffer.Position = 0;
        return buffer;
    }

    private static void SetCachedFormula(Stream stream, string cellReference, string formula, decimal amount)
    {
        stream.Position = 0;
        using var package = SpreadsheetDocument.Open(stream, true);
        var worksheet = package.WorkbookPart!.WorksheetParts.Single().Worksheet;
        var cell = worksheet.Descendants<Cell>().Single(item => item.CellReference?.Value == cellReference);
        cell.CellFormula = new CellFormula(formula);
        cell.DataType = CellValues.Number;
        cell.CellValue = new CellValue(amount.ToString(CultureInfo.InvariantCulture));
        worksheet.Save();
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

    private sealed class EmptyBankReader : IFormBankEntityReader
    {
        public Task<FormBankEntityRow?> FindAsync(string code, CancellationToken ct) => Task.FromResult<FormBankEntityRow?>(null);
        public Task<FormBankEntityRow?> FindUniqueNameAsync(string name, CancellationToken ct) => Task.FromResult<FormBankEntityRow?>(null);
        public Task<IReadOnlyList<FormBankEntityRow>> ListAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<FormBankEntityRow>>([]);
    }
}
