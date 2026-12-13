using System.Text;
using ArquitecturaBaseMultitenant.Application.Common.Text;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormCatalogSpreadsheetAuthoringBuilder(IFormCatalogSpreadsheet spreadsheets, IFormCatalogReader catalogs)
{
    private const int SampleRows = 3;
    private const int SampleCellLength = 64;
    private const int SampleBytes = 16 * 1024;

    internal async Task<Result<StructuredAuthoringSpreadsheetSample>> ReadAsync(string fileName, Stream content, CancellationToken ct)
    {
        var limits = FormCatalogFileResolver.Limits with { IncludeFirstRowAsData = true, MaxRows = FormCatalogLimits.MaxFileRows + 1 };
        var sheet = await spreadsheets.ReadAsync(fileName, content, limits, ct);
        return BuildSample(sheet);
    }

    internal static Result<StructuredAuthoringSpreadsheetSample> BuildSample(FormCatalogSheetRead sheet)
    {
        if (sheet.Status != FormCatalogSheetStatus.Read)
            return FormCatalogImportErrors.FileInvalid(overLimits: sheet.Status == FormCatalogSheetStatus.OverLimits);
        var first = sheet.Rows.Count > 0 && sheet.Rows[0].Number == 1 ? sheet.Rows[0] : null;
        var rows = first is null ? sheet.Rows.AsEnumerable() : sheet.Rows.Skip(1);
        for (var length = SampleCellLength; length > 0; length /= 2)
        {
            var sample = new StructuredAuthoringSpreadsheetSample(
                first is null ? [.. sheet.Headers.Select(header => SampleOf(header, length) ?? string.Empty)]
                    : [.. first.Cells.Select(cell => CellOf(cell, length) ?? string.Empty)],
                [.. rows.Take(SampleRows).Select(row => (IReadOnlyList<string?>)row.Cells
                    .Select(cell => CellOf(cell, length)).ToArray())],
                sheet.Rows.Count - (first is null ? 0 : 1));
            if (Encoding.UTF8.GetByteCount(FormAuthoringJson.Write(sample).GetRawText()) <= SampleBytes) return sample;
        }
        return FormCatalogImportErrors.FileInvalid(overLimits: true);
    }

    internal async Task<Result<StructuredAuthoringDraft>> BuildImportAsync(StructuredAuthoringRequest request, CancellationToken ct)
    {
        var input = FormAuthoringJson.Parse<SpreadsheetArguments>(request.Arguments, "catalog");
        if (input.IsFailure) return input.Error;
        if (input.Value.CatalogId is not { } id || id == Guid.Empty) return FormProposalErrors.Invalid("catalogId");
        var catalog = await catalogs.FindAsync(id, ct);
        if (catalog is null || catalog.Source != FormCatalogSource.Manual || !catalog.IsActive) return FormProposalErrors.NotFound;
        var presentation = await catalogs.FindPresentationAsync(id, ct);
        if (presentation is null) return FormProposalErrors.NotFound;
        var fields = FormCatalogField.ListFromJson(presentation.FieldsJson).Where(field => field.IsActive).ToArray();
        return Build(request, input.Value, catalog.Name, catalog.Description, catalog.ValueType, fields,
            FormAuthoringJson.Write(new { catalogId = id }), id);
    }

    internal static Result<StructuredAuthoringDraft> BuildNew(StructuredAuthoringRequest request, FormCatalog catalog, CreateFormCatalogRequest draft)
    {
        var input = FormAuthoringJson.Parse<SpreadsheetArguments>(request.Arguments, "catalog");
        if (input.IsFailure) return input.Error;
        if (catalog.Source != FormCatalogSource.Manual || draft.Items is { Count: > 0 }) return FormProposalErrors.Invalid("source");
        var fields = catalog.ReadFields().Where(field => field.IsActive).ToArray();
        return Build(request, input.Value, catalog.Name, catalog.Description, catalog.ValueType, fields, FormAuthoringJson.Write(draft), null);
    }

    private static Result<StructuredAuthoringDraft> Build(StructuredAuthoringRequest request, SpreadsheetArguments input,
        string name, string? description, FormCatalogValueType valueType, IReadOnlyList<FormCatalogField> fields,
        System.Text.Json.JsonElement draft, Guid? catalogId)
    {
        if (request.Spreadsheet is not { } spreadsheet || spreadsheet.AttachmentId == Guid.Empty)
            return FormProposalErrors.Invalid("file");
        var sample = spreadsheet.Sample;
        var columns = input.Columns;
        if (columns is null || !FormCatalogFileResolver.IsValidMapping(columns, sample.Headers.Count, valueType, fields))
            return FormProposalErrors.Invalid("columns");
        var firstIsData = input.HasHeaderRow == false && sample.Headers.Any(header => header.Length > 0);
        var rows = firstIsData ? new[] { (IReadOnlyList<string?>)sample.Headers }.Concat(sample.Rows).Take(SampleRows) : sample.Rows;
        var total = sample.Total + (firstIsData ? 1 : 0);
        if (total > FormCatalogLimits.MaxFileRows) return FormCatalogImportErrors.FileInvalid(overLimits: true);
        var content = new
        {
            name,
            description,
            valueType,
            source = FormCatalogSource.Manual,
            fields = fields.Select(field => new { field.Key, field.Name, field.Type }),
            columns = columns.Select(column => new
            {
                key = column.Key,
                column = column.Value,
                header = input.HasHeaderRow == false ? null : sample.Headers[column.Value - 1],
            }),
            rows = rows.Select(row => new
            {
                code = At(row, columns, "code"),
                text = At(row, columns, "text") ?? string.Empty,
                detail = At(row, columns, "detail"),
                value = At(row, columns, "value"),
                fields = fields.Where(field => columns.ContainsKey(field.Key))
                    .ToDictionary(field => field.Key, field => At(row, columns, field.Key), StringComparer.Ordinal),
            }),
            total,
        };
        return new StructuredAuthoringDraft(request.Kind, FormAuthoringJson.Write(content), draft, catalogId)
        {
            SpreadsheetAttachmentId = spreadsheet.AttachmentId,
            SpreadsheetColumns = columns,
            SpreadsheetHasHeaderRow = input.HasHeaderRow,
        };
    }

    private static string? At(IReadOnlyList<string?> row, IReadOnlyDictionary<string, int> columns, string key) =>
        columns.TryGetValue(key, out var column) && column <= row.Count ? row[column - 1] : null;

    private static string? CellOf(FormCatalogCell cell, int length) => SampleOf(cell.Number is { } number ? FormCatalogValueText.Number(number)
        : cell.Date is { } date ? FormCatalogValueText.Date(date) : cell.Text, length);

    private static string? SampleOf(string? value, int length)
    {
        var clean = TextNormalizer.Clean(value);
        if (clean is null || clean.Length <= length) return clean;
        if (char.IsHighSurrogate(clean[length - 1])) length--;
        return clean[..length];
    }

    private sealed record SpreadsheetArguments(Guid? CatalogId, IReadOnlyDictionary<string, int>? Columns, bool? HasHeaderRow);
}
