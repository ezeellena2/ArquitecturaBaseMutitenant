using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormDocumentValueResponseBuilder
{
    internal static FormRecordValueResponse? FromCapture(StructuredCapturedValue? value) => value switch
    {
        { Choices: { Count: > 0 } choices } => new FormRecordChoicesValueResponse([.. choices.Select(choice =>
            new FormRecordChoiceResponse(choice.ChoiceId, choice.Label, choice.Code, choice.Detail, choice.Value, null, []))]),
        { Number: { } number } => new FormRecordNumberValueResponse(FormCatalogValueText.Number(number)),
        { Date: { } date } => new FormRecordDateValueResponse(date),
        { Bool: { } flag } => new FormRecordBoolValueResponse(flag),
        { Text: { } text } => new FormRecordTextValueResponse(text),
        _ => null,
    };
}
