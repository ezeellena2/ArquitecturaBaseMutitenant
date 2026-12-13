using ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

public sealed class OperacionesExcelTests
{
    [Fact]
    public Task Control() => VerifyAsync(2);

    [Fact]
    public Task Kan773Total() => VerifyAsync(2, total: true);

    [Fact]
    public Task Kan773Limite() => VerifyAsync(50, total: true);

    [Fact]
    public Task Kan774Hojas() => VerifyAsync(2, split: true);

    [Fact]
    public Task Kan774PrimeraVacia() => VerifyAsync(2, split: true, emptyFirst: true);

    [Fact]
    public async Task Kan758RechazoLocal()
    {
        Guid[] documents = [Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()];
        var rows = new Rows(documents[1]);
        var clock = TimeProvider.System;
        var service = new FormAutoLoadService(rows, rows, clock, NullLogger<FormAutoLoadService>.Instance);
        var job = new AutoLoadFormDocument(Guid.NewGuid(), documents[0], Guid.NewGuid(),
            clock.GetUtcNow().UtcDateTime, documents, documents.Length);
        await service.ConsumeAsync(job, TestContext.Current.CancellationToken);
        Assert.Equal(documents, rows.Attempts.ToArray());
    }

    private sealed class Rows(Guid rejected) : IFormAutoLoadRowService, IFormDocumentOfferService
    {
        public List<Guid> Attempts { get; } = [];

        public Task<Result<bool>> TryLoadAsync(AutoLoadFormDocument message, CancellationToken ct)
        {
            Attempts.Add(message.DocumentId);
            return Task.FromResult(message.DocumentId == rejected
                ? Result.Failure<bool>(FormDocumentErrors.AlreadyResolved) : Result.Success(true));
        }

        public Task<Result> TryOfferAsync(AutoLoadFormDocument job, StructuredDocumentBatchRow? row, CancellationToken ct)
            => throw new InvalidOperationException("Este lote no ofrece filas.");
    }

    private static async Task VerifyAsync(int count, bool total = false, bool split = false, bool emptyFirst = false)
    {
        using var book = new XLWorkbook();
        var first = book.AddWorksheet("Lunes");
        var next = split ? book.AddWorksheet("Martes") : first;
        var expected = Enumerable.Range(1, count).Select(i => (decimal?)(i * 100)).ToArray();
        if (!emptyFirst) AddRows(first, split ? expected.Take(1) : expected);
        if (split) AddRows(next, emptyFirst ? expected : expected.Skip(1));

        using var buffer = new MemoryStream();
        if (total)
        {
            var table = first.Range(1, 1, count + 1, 2).CreateTable("Pagos");
            table.ShowTotalsRow = true;
            table.Field("Concepto").TotalsRowLabel = "Total";
            table.Field("Importe").TotalsRowFunction = XLTotalsRowFunction.Sum;
        }
        book.SaveAs(buffer);
        if (total) SetCachedTotal(buffer, count, expected.Sum()!.Value);
        buffer.Position = 0;
        var reader = new FormDocumentTextExtractor(new FormCatalogSpreadsheet(), PdfInspectionTestFactory.CreateReader());
        var result = await reader.PrepareAsync(buffer, FileMediaTypes.ExcelOpenXml, true, 10, TestContext.Current.CancellationToken);
        Assert.NotNull(result.Sheet);
        var amounts = result.Sheet.Rows.Select(row => row.Cells[1].Number).ToArray();
        Assert.Equal(expected, amounts);
        Assert.Equal(expected.Sum(), amounts.Sum());
    }

    private static void AddRows(IXLWorksheet sheet, IEnumerable<decimal?> amounts)
    {
        sheet.Cell(1, 1).Value = "Concepto";
        sheet.Cell(1, 2).Value = "Importe";
        var row = 2;
        foreach (var amount in amounts)
        {
            sheet.Cell(row, 1).Value = $"Cobro {amount}";
            sheet.Cell(row++, 2).Value = amount!.Value;
        }
    }

    // Excel deja el resultado de la fórmula en el archivo. No dependemos del motor de cálculo del generador.
    private static void SetCachedTotal(Stream stream, int count, decimal amount)
    {
        stream.Position = 0;
        using (var package = SpreadsheetDocument.Open(stream, true))
        {
            var sheet = package.WorkbookPart!.WorksheetParts.Single().Worksheet;
            var cell = sheet.Descendants<Cell>().Single(c => c.CellReference?.Value == $"B{count + 2}");
            cell.CellFormula = new CellFormula($"SUM(B2:B{count + 1})");
            cell.DataType = CellValues.Number;
            cell.CellValue = new CellValue(amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            sheet.Save();
        }
        stream.Position = 0;
        using var check = new XLWorkbook(stream);
        if (!check.Worksheet(1).Tables.Single().ShowTotalsRow ||
            check.Worksheet(1).Cell(count + 2, 2).CachedValue.GetNumber() != (double)amount)
            throw new InvalidDataException("El libro de prueba perdió su total.");
    }
}
