using System.Text;
using System.Xml;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms;

internal sealed class FormDocumentTextExtractor(IFormCatalogSpreadsheet spreadsheet, BoundedPdfReader pdf) : IFormDocumentTextExtractor
{
    private const int MaxTextCharacters = 64 * 1024;
    private const int MaxSpreadsheetRows = 50;
    private const long MaxSourceBytes = 100_000_000;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(15);
    private static readonly FormCatalogFileLimits SheetLimits = new(FormCatalogLimits.MaxFileColumns, FormCatalogLimits.MaxFileRows,
        FormCatalogLimits.MaxFileCells, FormCatalogLimits.MaxFileUncompressedBytes, FormCatalogLimits.MaxFileEntries)
    { IdentifyTotals = true };

    public async Task<FormDocumentPreparation> PrepareAsync(Stream content, string mediaType, bool fromWhatsApp,
        int maxPdfPages, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ReadTimeout);
        try
        {
            limit.Token.ThrowIfCancellationRequested();
            if (mediaType is FileMediaTypes.Jpeg or FileMediaTypes.Png) return new();
            if (mediaType == FileMediaTypes.Pdf) return await ReadPdfAsync(content, maxPdfPages, ct);
            if (mediaType is not (FileMediaTypes.WordOpenXml or FileMediaTypes.ExcelOpenXml or FileMediaTypes.PlainText)
                || fromWhatsApp && mediaType == FileMediaTypes.PlainText) return Unreadable();
            await using var buffer = PrivateFileBuffer.Create();
            if (!await CopyBoundedAsync(content, buffer, limit.Token)) return Unreadable();
            return mediaType switch
            {
                FileMediaTypes.WordOpenXml => ReadWord(buffer, limit.Token),
                FileMediaTypes.ExcelOpenXml => await ReadSheetAsync(buffer, "document.xlsx", limit.Token),
                FileMediaTypes.PlainText => await ReadSheetAsync(buffer, "document.csv", limit.Token),
                _ => Unreadable(),
            };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && limit.IsCancellationRequested)
        {
            return Unreadable();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or FormatException or ArgumentException
            or XmlException or OpenXmlPackageException)
        {
            return Unreadable();
        }
    }

    private static async Task<bool> CopyBoundedAsync(Stream input, Stream output, CancellationToken ct)
    {
        var bytes = new byte[PrivateFileBuffer.BufferSize];
        int read;
        while ((read = await input.ReadAsync(bytes.AsMemory(), ct)) > 0)
        {
            if (output.Length + read > MaxSourceBytes) return false;
            await output.WriteAsync(bytes.AsMemory(0, read), ct);
        }
        output.Position = 0;
        return output.Length > 0;
    }

    private async Task<FormDocumentPreparation> ReadPdfAsync(Stream content, int maxPages, CancellationToken ct)
    {
        var probe = await pdf.InspectAsync(content, ct);
        if (probe.Kind == PdfInspectionKind.RequiresPassword) return new(UnreadReason: FormDocumentUnreadReason.Protected);
        if (probe.Kind == PdfInspectionKind.LimitExceeded)
            return new(UnreadReason: FormDocumentUnreadReason.Unreadable, PdfReadLimitExceeded: true);
        if (probe.Kind == PdfInspectionKind.Invalid) return Unreadable();
        return probe.PageCount > maxPages
            ? new(PageCount: probe.PageCount, UnreadReason: FormDocumentUnreadReason.TooManyPages)
            : new(PageCount: probe.PageCount);
    }

    private static FormDocumentPreparation ReadWord(Stream content, CancellationToken ct)
    {
        using var document = WordprocessingDocument.Open(content, false, new OpenSettings { MaxCharactersInPart = MaxTextCharacters });
        if (document.DocumentType != WordprocessingDocumentType.Document || document.MainDocumentPart is not { } part) return Unreadable();
        using var reader = OpenXmlReader.Create(part);
        var value = new StringBuilder();
        while (reader.Read())
        {
            ct.ThrowIfCancellationRequested();
            if (reader.IsStartElement && reader.ElementType == typeof(Text)) value.Append(reader.GetText());
            if (reader.IsEndElement && reader.ElementType == typeof(Paragraph)) value.Append('\n');
            if (value.Length > MaxTextCharacters) return Unreadable();
        }
        var text = value.ToString().Trim();
        return text.Length == 0 ? Unreadable() : new(Text: text);
    }

    private async Task<FormDocumentPreparation> ReadSheetAsync(Stream content, string formatName, CancellationToken ct)
    {
        var sheet = await spreadsheet.ReadAsync(formatName, content, SheetLimits, ct);
        if (sheet.Status != FormCatalogSheetStatus.Read) return Unreadable();
        var rows = sheet.Rows.Where(row => !row.IsTotalsRow).ToArray();
        if (rows.Length == 0) return Unreadable();
        return rows.Length > MaxSpreadsheetRows
            ? new(UnreadReason: FormDocumentUnreadReason.Unreadable, SpreadsheetRowsExceeded: true)
            : new(Sheet: sheet with { Rows = rows });
    }

    private static FormDocumentPreparation Unreadable() => new(UnreadReason: FormDocumentUnreadReason.Unreadable);
}
