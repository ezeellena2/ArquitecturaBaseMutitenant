using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormRecordSubmissionReceiptBuilder
{
    internal static List<FormEntryCalculationResponse> Calculations(FormStoredRecordSnapshotRow record)
    {
        var questions = FormDraft.QuestionsFromJson(record.QuestionsJson);
        var hidden = record.HiddenFieldIds.ToHashSet();
        var roots = record.Values.Where(value => value.Type == FormQuestionType.Calculation).ToDictionary(value => value.FieldId);
        var items = record.ItemValues.Where(item => item.Value.Type == FormQuestionType.Calculation)
            .ToDictionary(item => ((int)item.RowPosition, item.Value.FieldId), item => item.Value);
        var count = (int)(record.Values.SingleOrDefault(value => value.Type == FormQuestionType.Rows)?.NumberValue ?? 0);
        var calculations = new List<FormEntryCalculationResponse>();
        foreach (var question in questions.Where(question => question.Type == FormQuestionType.Calculation))
        {
            if (question.RowsOf is { } block)
            {
                if (hidden.Contains(block)) continue;
                for (var index = 0; index < count; index++)
                    calculations.Add(new(question.FieldId, Value(items.GetValueOrDefault((index, question.FieldId)))) { RowIndex = index });
            }
            else if (!hidden.Contains(question.FieldId))
            {
                calculations.Add(new(question.FieldId, Value(roots.GetValueOrDefault(question.FieldId))));
            }
        }
        return calculations;
    }

    private static FormRecordValueResponse? Value(FormStoredRecordValueRow? row) => row switch
    {
        { NumberValue: { } number, Currency: { } currency } =>
            new FormRecordMoneyValueResponse(new Money(number, CurrencyCode.Create(currency).Value)),
        { NumberValue: { } number } => new FormRecordNumberValueResponse(FormCatalogValueText.Number(number)),
        _ => null,
    };
}
