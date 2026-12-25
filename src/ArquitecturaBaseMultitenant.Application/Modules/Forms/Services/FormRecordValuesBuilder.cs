using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Valores listos para escribir de una respuesta y los campos de catálogo que sellan (E14, B9; E15, F15).</summary>
internal sealed record FormRecordPreparedValues(
    List<Func<Guid, FormRecordValue>> ValueFactories,
    Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> SealedCatalogFields);

/// <summary>Catálogos y opciones tomados con lock para comprobar y sellar las opciones de una respuesta (E14, B9).</summary>
internal sealed record FormRecordCatalogContext(
    IReadOnlyDictionary<Guid, FormCatalog> Catalogs,
    IReadOnlyDictionary<(Guid CatalogId, Guid ItemId), FormCatalogItem> Items,
    IReadOnlyDictionary<(Guid SourceCatalogId, Guid OptionId), string> SourceOptionTexts)
{
    /// <summary>
    /// En una corrección, los campos sellados de cada opción que ya tenía la respuesta, por pregunta y opción: la opción que no
    /// cambió conserva su precio de entonces, y corregir otra cosa no mueve los cálculos.
    /// </summary>
    public IReadOnlyDictionary<(Guid FieldId, Guid ChoiceId), string> KeptChoiceFields { get; init; } =
        new Dictionary<(Guid FieldId, Guid ChoiceId), string>();

    public static FormRecordCatalogContext Empty { get; } = new(
        new Dictionary<Guid, FormCatalog>(),
        new Dictionary<(Guid, Guid), FormCatalogItem>(),
        new Dictionary<(Guid, Guid), string>());
}

/// <summary>
/// Comprueba cada valor capturado contra su pregunta y arma los valores a escribir, con el texto de las opciones de catálogo y sus campos
/// sellados tal como estaban al responder (E14, B9 y §10; E15, F15). No lee ni escribe: recibe los catálogos ya tomados.
/// </summary>
internal static class FormRecordValuesBuilder
{
    public static Result<FormRecordPreparedValues> Prepare(
        IReadOnlyList<FormDraftQuestion> questions,
        Dictionary<Guid, StructuredCapturedValue> byFieldId,
        FormRecordCatalogContext catalogContext,
        string? fieldPath = null)
    {
        var factories = new List<Func<Guid, FormRecordValue>>(questions.Count);
        var sealedCatalogFields = new Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField>();

        foreach (var question in questions)
        {
            byFieldId.TryGetValue(question.FieldId, out var captured);
            var step = PrepareQuestionValues(question, captured, catalogContext, factories, sealedCatalogFields);
            if (step.IsFailure)
                return fieldPath is null ? ChannelError(step.Error) : FormEntryErrors.At($"{fieldPath}.{question.FieldId:D}", step.Error);
        }

        return new FormRecordPreparedValues(factories, sealedCatalogFields);
    }

    /// <summary>Sin campo donde mostrarlo, un número se rechaza con el código que ya usa el canal que recibió la respuesta.</summary>
    private static Error ChannelError(Error error) =>
        error.Code is FormRecordErrors.NumberInvalidCode or FormRecordErrors.NumberDecimalsCode ? FormRecordErrors.InvalidResponse : error;

    private static Result PrepareQuestionValues(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        FormRecordCatalogContext catalogContext,
        List<Func<Guid, FormRecordValue>> factories,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        if (captured?.Location is not null && question.Type != FormQuestionType.Location)
            return FormRecordErrors.InvalidResponse;
        if (captured?.Email is not null && question.Type != FormQuestionType.Email)
            return FormRecordErrors.InvalidResponse;

        return question.Type switch
        {
            FormQuestionType.ShortText or FormQuestionType.LongText => PrepareTextValue(question, captured, factories),
            FormQuestionType.Email => PrepareEmail(question, captured, factories),
            FormQuestionType.Number => PrepareNumberValue(question, captured, factories),
            FormQuestionType.Date => PrepareDateValue(question, captured, factories),
            FormQuestionType.YesNo => PrepareYesNoValue(question, captured, factories),
            FormQuestionType.Location => PrepareLocation(question, captured, factories),
            FormQuestionType.Choice or FormQuestionType.MultiChoice =>
                PrepareChoiceValues(question, captured, catalogContext, factories, sealedCatalogFields),
            FormQuestionType.Photo or FormQuestionType.Document when captured is null => Result.Success(),
            _ => FormRecordErrors.InvalidResponse,
        };
    }

    private static Result PrepareEmail(FormDraftQuestion question, StructuredCapturedValue? captured, List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is { Text: not null } or { Number: not null } or { Date: not null } or { Bool: not null } or { Choices: not null })
            return EmailErrors.Invalid;
        if (captured?.Email is not { } email) return question.Required ? EmailErrors.Invalid : Result.Success();

        var id = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForEmail(recordId, id, email));
        return Result.Success();
    }

    private static Result PrepareLocation(FormDraftQuestion question, StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is { Text: not null } or { Number: not null } or { Date: not null } or { Bool: not null } or { Choices: not null })
            return FormRecordErrors.LocationInvalid;
        if (captured?.Location is not { } point)
            return question.Required ? FormRecordErrors.LocationInvalid : Result.Success();
        if (StructuredRecordLocation.Create(point.Latitude, point.Longitude, point.AccuracyMeters) is not { } location)
            return FormRecordErrors.LocationInvalid;

        var field = question.FieldId;
        factories.Add(record => FormRecordValue.ForLocation(record, field, 0, location.Latitude));
        factories.Add(record => FormRecordValue.ForLocation(record, field, 1, location.Longitude));
        if (location.AccuracyMeters is { } accuracy)
            factories.Add(record => FormRecordValue.ForLocation(record, field, 2, accuracy));
        return Result.Success();
    }

    private static Result PrepareTextValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Number is not null || captured.Date is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        var raw = captured?.Text;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            return FormRecordErrors.InvalidResponse;
        }

        var trimmed = raw.Trim();
        var max = question.MaxLength ?? (question.Type == FormQuestionType.ShortText ? StructuredAnswerRules.DefaultShortTextChars : StructuredAnswerRules.DefaultLongTextChars);
        if (trimmed.Length > max || trimmed.Length > FormsTextLimits.RecordTextValue)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var fieldId = question.FieldId;
        var type = question.Type;
        factories.Add(recordId => FormRecordValue.ForText(recordId, fieldId, type, trimmed));
        return Result.Success();
    }

    private static Result PrepareNumberValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Date is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Number is not { } number)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var canonical = FormCatalogValueText.Number(number);
        var unsigned = canonical.StartsWith('-') ? canonical[1..] : canonical;
        var dot = unsigned.IndexOf('.', StringComparison.Ordinal);
        var intPart = dot < 0 ? unsigned : unsigned[..dot];
        var decPart = dot < 0 ? string.Empty : unsigned[(dot + 1)..];
        var allowedDecimals = question.Decimals ?? 0;

        if (intPart.TrimStart('0').Length > StructuredAnswerRules.MaxNumberIntegerDigits) return FormRecordErrors.NumberInvalid;
        if (decPart.TrimEnd('0').Length > allowedDecimals) return FormRecordErrors.NumberDecimals;

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForNumber(recordId, fieldId, number));
        return Result.Success();
    }

    private static Result PrepareDateValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Bool is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Date is not { } date)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForDate(recordId, fieldId, date));
        return Result.Success();
    }

    private static Result PrepareYesNoValue(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        List<Func<Guid, FormRecordValue>> factories)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Date is not null || captured.Choices is not null))
            return FormRecordErrors.InvalidResponse;

        if (captured?.Bool is not { } boolean)
        {
            return question.Required ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        var fieldId = question.FieldId;
        factories.Add(recordId => FormRecordValue.ForYesNo(recordId, fieldId, boolean));
        return Result.Success();
    }

    private static Result PrepareChoiceValues(
        FormDraftQuestion question,
        StructuredCapturedValue? captured,
        FormRecordCatalogContext catalogContext,
        List<Func<Guid, FormRecordValue>> factories,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        if (captured is not null && (captured.Text is not null || captured.Number is not null || captured.Date is not null || captured.Bool is not null))
            return FormRecordErrors.InvalidResponse;

        var choices = captured?.Choices;
        var min = question.Type == FormQuestionType.MultiChoice
            ? (question.MinSelections ?? (question.Required ? 1 : 0))
            : (question.Required ? 1 : 0);
        var max = question.Type == FormQuestionType.MultiChoice
            ? (question.MaxSelections ?? FormDraft.MaxMultiChoiceOptions)
            : 1;

        if (choices is null || choices.Count == 0)
        {
            return min > 0 ? FormRecordErrors.InvalidResponse : Result.Success();
        }

        if (choices.Count < min || choices.Count > max || choices.Count > FormDraft.MaxMultiChoiceOptions)
        {
            return FormRecordErrors.InvalidResponse;
        }

        var seenIds = new HashSet<Guid>();
        var ownOptions = question.CatalogId is null
            ? question.Options.ToDictionary(opt => opt.ChoiceId, opt => opt.Label)
            : null;

        for (var pos = 0; pos < choices.Count; pos++)
        {
            var chosen = choices[pos];
            if (chosen is null || chosen.ChoiceId == Guid.Empty || !seenIds.Add(chosen.ChoiceId))
            {
                return FormRecordErrors.InvalidResponse;
            }

            var position = (short)pos;
            var fieldId = question.FieldId;
            var type = question.Type;

            if (question.CatalogId is not { } catalogId)
            {
                if (!ownOptions!.TryGetValue(chosen.ChoiceId, out var ownLabel))
                {
                    return FormRecordErrors.InvalidResponse;
                }

                var choiceId = chosen.ChoiceId;
                factories.Add(recordId => FormRecordValue.ForChoice(recordId, fieldId, type, position, choiceId, ownLabel));
                continue;
            }

            if (chosen.CatalogId is not null && chosen.CatalogId != catalogId)
            {
                return FormRecordErrors.InvalidResponse;
            }

            if (!catalogContext.Catalogs.TryGetValue(catalogId, out var catalog))
            {
                return FormRecordErrors.OptionWithdrawn(question.Label);
            }

            string? sealedChoiceFieldsJson = null;
            if (catalog.Source == FormCatalogSource.Manual)
            {
                // T20: en un catálogo a mano, la opción debe seguir activa bajo el bloqueo del catálogo; si no, OptionWithdrawn sin emitir número.
                if (!catalog.IsActive
                    || !catalogContext.Items.TryGetValue((catalogId, chosen.ChoiceId), out var item)
                    || !item.IsActive)
                {
                    return FormRecordErrors.OptionWithdrawn(question.Label);
                }

                sealedChoiceFieldsJson = SealItemFields(
                    catalog,
                    item,
                    catalogContext.SourceOptionTexts,
                    question.FieldId,
                    sealedCatalogFields);
                if (catalogContext.KeptChoiceFields.TryGetValue((question.FieldId, chosen.ChoiceId), out var kept))
                    sealedChoiceFieldsJson = kept;
            }

            if (string.IsNullOrWhiteSpace(chosen.Label))
            {
                return FormRecordErrors.InvalidResponse;
            }

            var capturedChoiceId = chosen.ChoiceId;
            var capturedLabel = chosen.Label;
            var capturedCode = chosen.Code;
            var capturedDetail = chosen.Detail;
            var capturedValue = chosen.Value;
            factories.Add(recordId => FormRecordValue.ForChoice(
                recordId,
                fieldId,
                type,
                position,
                capturedChoiceId,
                capturedLabel,
                catalogId,
                capturedCode,
                capturedDetail,
                capturedValue,
                sealedChoiceFieldsJson));
        }

        return Result.Success();
    }

    private static string? SealItemFields(
        FormCatalog catalog,
        FormCatalogItem item,
        IReadOnlyDictionary<(Guid SourceCatalogId, Guid OptionId), string> sourceOptionTexts,
        Guid questionFieldId,
        Dictionary<(Guid FieldId, Guid CatalogFieldId), FormCatalogField> sealedCatalogFields)
    {
        var activeFields = catalog.ReadFields().Where(f => f.IsActive).OrderBy(f => f.Position).ToArray();
        if (activeFields.Length == 0) return null;

        var storedValues = item.ReadFieldValues();
        var sealedList = new List<FormSealedChoiceField>(activeFields.Length);

        foreach (var field in activeFields)
        {
            if (!storedValues.TryGetValue(field.Key, out var raw) || FormCatalogFieldValues.IsBlank(raw))
            {
                continue;
            }

            JsonElement sealedValue;
            if (field.Type == FormCatalogFieldType.Catalog && field.SourceCatalogId is { } sourceCatalogId)
            {
                if (FormCatalogFieldValues.OptionIdOf(raw) is not { } sourceOptionId
                    || !sourceOptionTexts.TryGetValue((sourceCatalogId, sourceOptionId), out var sourceText))
                {
                    continue;
                }

                sealedValue = JsonSerializer.SerializeToElement(sourceText);
            }
            else
            {
                sealedValue = raw;
            }

            sealedList.Add(new FormSealedChoiceField(field.Id, field.Key, field.Name, field.Type, sealedValue, field.Role));
            sealedCatalogFields[(questionFieldId, field.Id)] = field;
        }

        return sealedList.Count == 0 ? null : FormSealedChoiceField.ToJson(sealedList);
    }
}
