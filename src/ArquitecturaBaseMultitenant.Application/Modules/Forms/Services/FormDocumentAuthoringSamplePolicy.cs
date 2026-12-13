using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormDocumentAuthoringSamplePolicy
{
    internal static IReadOnlyList<FormDocumentFieldResponse> Project(FormAuthoringFormContent preview,
        IReadOnlyList<FormQuestionInput>? inputs, IReadOnlyList<StructuredCapturedValue>? captured)
    {
        if (captured is null || inputs is null) return [];
        var samples = captured.Where(sample => sample is not null).GroupBy(sample => sample.FieldId)
            .ToDictionary(group => group.Key, group => group.First());
        return [.. inputs.Zip(preview.Questions).Where(row => row.First.ClientFieldId is { } alias && samples.ContainsKey(alias))
            .Select(row => new FormDocumentFieldResponse(row.Second.FieldId, row.Second.Label, FormDocumentFieldState.Read,
                ToValue(row.Second.Type, samples[row.First.ClientFieldId!.Value]), null, []))
            .Where(sample => sample.Proposed is not null)];
    }

    private static FormRecordValueResponse? ToValue(FormQuestionType type, StructuredCapturedValue value) => (type, value) switch
    {
        (FormQuestionType.ShortText or FormQuestionType.LongText, { Text.Length: > 0 and <= 2000 } text) =>
            new FormRecordTextValueResponse(text.Text),
        (FormQuestionType.Number, { Number: { } number }) =>
            new FormRecordNumberValueResponse(VersionWireFormatter.FormatPlainDecimal(number)),
        (FormQuestionType.Date, { Date: { } date }) => new FormRecordDateValueResponse(date),
        (FormQuestionType.YesNo, { Bool: { } yes }) => new FormRecordBoolValueResponse(yes),
        _ => null,
    };
}
