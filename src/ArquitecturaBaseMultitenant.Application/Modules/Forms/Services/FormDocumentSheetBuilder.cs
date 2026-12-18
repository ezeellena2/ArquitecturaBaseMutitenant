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
        var rows = sheet.Rows.Where(row => !row.IsTotalsRow).ToArray();
        var filtered = new List<FormDocumentSheetValueRow>(rows.Length);
        var banks = await policy.LoadBankSnapshotAsync(candidate.Reading, ct);
        foreach (var row in rows)
        {
            var proposed = new List<StructuredDocumentProposedValue>(fields.Length);
            HashSet<Guid>? ambiguousFields = null;
            var skippedTableTotal = false;
            foreach (var field in fields)
            {
                var cell = row.Cells.ElementAtOrDefault(columns[field.FieldId]);
                if (cell is { IsTableTotal: true }) { skippedTableTotal = true; continue; }
                if (ReadCell(field, cell) is not { } value) continue;
                proposed.Add(value);
                if (cell is { IsAmbiguousAggregate: true }) (ambiguousFields ??= []).Add(field.FieldId);
            }
            if (proposed.Count == 0 && skippedTableTotal) continue;
            var checkedValues = await policy.CheckAsync(candidate, new StructuredDocumentExtraction(proposed), banks, ct);
            if (ambiguousFields is not null)
                checkedValues = [.. checkedValues.Select(item => ambiguousFields.Contains(item.FieldId) && item.Status == FormFixedValidationStatus.Valid
                    ? item with { Status = FormFixedValidationStatus.Review } : item)];
            filtered.Add(new(row.Number, checkedValues));
        }
        return filtered;
    }

    internal static StructuredDocumentProposedValue? ReadCell(StructuredDocumentQuestion field, FormCatalogCell? cell)
    {
        if (cell is null || cell.IsTableTotal) return null;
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
