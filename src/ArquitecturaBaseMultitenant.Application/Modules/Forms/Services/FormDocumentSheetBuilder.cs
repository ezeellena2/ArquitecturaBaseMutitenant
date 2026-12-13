using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Convierte los valores en el servidor. El modelo sólo devuelve la correspondencia entre columnas y campos.</summary>
internal sealed class FormDocumentSheetBuilder(FormDocumentValuePolicy policy)
{
    internal async Task<IReadOnlyList<FormDocumentSheetValueRow>> BuildAsync(FormCatalogSheetRead sheet, FormDocumentCandidate candidate,
        StructuredDocumentSheetMap map, CancellationToken ct)
    {
        if (map.DefinitionId != candidate.Model.DefinitionId) return [];
        var columns = map.Columns.ToDictionary(item => item.FieldId, item => item.ColumnIndex);
        var fields = candidate.Model.Questions.Where(question => columns.ContainsKey(question.FieldId)).ToArray();
        var filtered = new List<FormDocumentSheetValueRow>(sheet.Rows.Count);
        var banks = await policy.LoadBankSnapshotAsync(candidate.Reading, ct);
        foreach (var row in sheet.Rows)
        {
            var extraction = new StructuredDocumentExtraction([.. fields.Select(field => ReadCell(field, row.Cells.ElementAtOrDefault(columns[field.FieldId])))
                .OfType<StructuredDocumentProposedValue>()]);
            filtered.Add(new(row.Number, await policy.CheckAsync(candidate, extraction, banks, ct)));
        }
        return filtered;
    }

    internal static StructuredDocumentProposedValue? ReadCell(StructuredDocumentQuestion field, FormCatalogCell? cell)
    {
        if (cell is null) return null;
        var raw = string.IsNullOrWhiteSpace(cell.Text) ? FormCatalogValueText.Of(cell.Date, cell.Number) : cell.Text.Trim();
        if (string.IsNullOrEmpty(raw)) return null;
        StructuredCapturedValue? value = field.Type switch
        {
            StructuredQuestionType.Number when cell.Number is { } typedNumber => new(field.FieldId, Number: typedNumber),
            StructuredQuestionType.Date when cell.Date is { } typedDay => new(field.FieldId, Date: typedDay),
            StructuredQuestionType.Number when FormCatalogValueText.TryParseNumber(raw, false, out var number) => new(field.FieldId, Number: number),
            StructuredQuestionType.Date when FormCatalogValueText.TryParseDate(raw, out var day) => new(field.FieldId, Date: day),
            StructuredQuestionType.YesNo when FormConditionOperators.TryParseBoolean(raw, out var yes) => new(field.FieldId, Bool: yes),
            StructuredQuestionType.ShortText or StructuredQuestionType.LongText or StructuredQuestionType.Choice or StructuredQuestionType.Email =>
                new(field.FieldId, Text: raw),
            _ => null,
        };
        return value is null ? null : new(value);
    }
}
