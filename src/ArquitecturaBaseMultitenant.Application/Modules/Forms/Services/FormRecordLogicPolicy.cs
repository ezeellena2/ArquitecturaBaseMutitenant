using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed record FormRecordCapturePlan(
    IReadOnlyList<FormDraftQuestion> Questions,
    Dictionary<Guid, StructuredCapturedValue> Values,
    IReadOnlyList<Guid> HiddenFields,
    FormDraftQuestion? Block,
    IReadOnlyList<FormDraftQuestion> RowQuestions,
    IReadOnlyList<Dictionary<Guid, StructuredCapturedValue>> Rows)
{
    public ILookup<Guid, StructuredCapturedValue> ValuesByField() =>
        Values.Values.Concat(Rows.SelectMany(row => row.Values)).ToLookup(value => value.FieldId);
}

internal sealed record FormRecordSealedCapture(FormRecordCapturePlan Plan, FormRecordPreparedValues Top,
    IReadOnlyList<FormRecordPreparedValues> Rows)
{
    public IEnumerable<KeyValuePair<(Guid FieldId, Guid CatalogFieldId), FormCatalogField>> CatalogFields() =>
        Top.SealedCatalogFields.Concat(Rows.SelectMany(row => row.SealedCatalogFields)).DistinctBy(field => field.Key);
}

/// <summary>Reevalúa visibilidad y alcance contra la versión sellada antes de validar y sellar los valores.</summary>
internal static class FormRecordLogicPolicy
{
    public static Result<FormRecordCapturePlan> Prepare(IReadOnlyList<FormDraftQuestion> questions, StructuredRecordCapture capture,
        string channel = FormRecord.WhatsAppChannel, IReadOnlyCollection<Guid>? retainedFileFields = null)
    {
        var top = questions.Where(question => question.RowsOf is null).ToArray();
        var fields = top.Where(IsInput).Select(question => question.FieldId).ToHashSet();
        var isWeb = channel == FormRecord.WebChannel;
        var received = CaptureMap(capture.Values, fields);
        if (received is null || !capture.InvalidFieldIds.IsSubsetOf(fields)) return FormRecordErrors.InvalidResponse;

        var files = capture.Files.Select(file => file.FieldId).Concat(retainedFileFields ?? []).ToHashSet();
        var visible = new List<FormDraftQuestion>(top.Length);
        var hidden = new HashSet<Guid>();
        var previous = new Dictionary<Guid, FormQuestionType>(top.Length);
        foreach (var question in top)
        {
            var shown = IsVisible(question.VisibleIf, previous, received, files);
            if (shown.IsFailure) return shown.Error;
            previous.Add(question.FieldId, question.Type);
            if (shown.Value && (question.DependsOnFieldId is not { } source || !hidden.Contains(source)))
            {
                if (capture.InvalidFieldIds.Contains(question.FieldId))
                    return isWeb ? FormEntryErrors.At($"questions.{question.FieldId:D}", InvalidInput(question.Type)) : FormRecordErrors.InvalidResponse;
                visible.Add(question);
            }
            else
            {
                received.Remove(question.FieldId);
                files.Remove(question.FieldId);
                hidden.Add(question.FieldId);
            }
        }

        var block = top.SingleOrDefault(question => question.Type == FormQuestionType.Rows);
        var children = questions.Where(question => question.RowsOf is not null && question.RowsOf == block?.FieldId).ToArray();
        var maxRows = isWeb ? FormDraftLogic.MaxRows : StructuredAnswerRules.MaxItemsPerFlow;
        var rows = PrepareRows(capture.Rows, block, children, maxRows);
        return rows.IsSuccess
            ? new FormRecordCapturePlan(visible, received, [.. hidden], block, children, rows.Value)
            : isWeb && block is not null ? FormEntryErrors.At($"questions.{block.FieldId:D}", rows.Error) : rows.Error;
    }

    private static Error InvalidInput(FormQuestionType type) => type switch
    {
        FormQuestionType.Location => FormRecordErrors.LocationInvalid,
        FormQuestionType.Email => EmailErrors.Invalid,
        FormQuestionType.Number => FormRecordErrors.NumberInvalid,
        _ => FormRecordErrors.InvalidResponse,
    };

    public static Result<FormRecordSealedCapture> Seal(FormRecordCapturePlan plan, FormRecordCatalogContext catalogContext,
        string channel = FormRecord.WhatsAppChannel)
    {
        var isWeb = channel == FormRecord.WebChannel;
        if (InvalidDependentSelection(plan, catalogContext) is { } invalid)
        {
            var error = FormRecordErrors.OptionWithdrawn(invalid.Label);
            return isWeb ? FormEntryErrors.At($"questions.{invalid.FieldId:D}", error) : error;
        }
        var top = FormRecordValuesBuilder.Prepare([.. plan.Questions.Where(IsInput)], plan.Values, catalogContext,
            isWeb ? "questions" : null);
        if (top.IsFailure) return top.Error;

        var rowQuestions = plan.RowQuestions.Where(IsInput).ToArray();
        var rows = new List<FormRecordPreparedValues>(plan.Rows.Count);
        foreach (var values in plan.Rows)
        {
            var row = FormRecordValuesBuilder.Prepare(rowQuestions, values, catalogContext,
                isWeb ? $"questions.{plan.Block!.FieldId:D}.{rows.Count}" : null);
            if (row.IsFailure)
                return row.Error.Code == FormRecordErrors.InvalidResponseCode ? FormRecordErrors.RowsInvalid : row.Error;
            rows.Add(row.Value);
        }

        return new FormRecordSealedCapture(plan, top.Value, rows);
    }

    private static FormDraftQuestion? InvalidDependentSelection(FormRecordCapturePlan plan, FormRecordCatalogContext context)
    {
        foreach (var question in plan.Questions)
        {
            if (question.DependsOnFieldId is not { } source || question.CatalogId is not { } catalogId
                || plan.Values.GetValueOrDefault(question.FieldId)?.Choices is not { Count: > 0 } selected) continue;
            if (plan.Values.GetValueOrDefault(source)?.Choices is not [{ ChoiceId: var sourceOption }]
                || !SelectedEntriesMatch(question, context, catalogId, selected, sourceOption))
                return question;
        }

        return null;
    }

    private static bool SelectedEntriesMatch(FormDraftQuestion question, FormRecordCatalogContext context, Guid catalogId,
        IReadOnlyList<StructuredChosenOption> selected, Guid sourceOption)
    {
        if (!context.Catalogs.TryGetValue(catalogId, out var catalog)) return false;
        var fields = catalog.ReadFields().Where(field => field.IsActive && field.Role == FormCatalogFieldRole.Filter)
            .ToDictionary(field => field.Id);
        var dependentFilters = question.RecipientFilters!.Where(filter => filter.Mode == FormRecipientFilterMode.Answer).ToArray();
        foreach (var choice in selected)
        {
            if (choice is null || !context.Items.TryGetValue((catalogId, choice.ChoiceId), out var item)) return false;
            var values = item.ReadFieldValues();
            if (dependentFilters.Any(filter => !fields.TryGetValue(filter.FieldId, out var field)
                || FormCatalogFieldValues.StoredOptionId(values, field.Key) != sourceOption)) return false;
        }

        return true;
    }

    public static (List<FormRecordValue> Values, List<FormRecordRowValue> Rows) Materialize(
        Guid recordId, FormRecordSealedCapture capture, IReadOnlySet<(Guid CatalogId, Guid MemberId)> redactedChoices)
    {
        var rows = new List<FormRecordRowValue>();
        var byRow = new List<Dictionary<Guid, FormRecordValue>>(capture.Rows.Count);
        if (capture.Plan.Block is { } block)
        {
            for (short position = 0; position < capture.Rows.Count; position++)
            {
                var items = MaterializeGroup(recordId, capture.Rows[position], capture.Plan.RowQuestions);
                rows.AddRange(items.Select(item => FormRecordRowValue.From(block.FieldId, position, item,
                    redactChoicePresentation: item.CatalogId is { } catalogId && item.ChoiceId is { } choiceId
                        && redactedChoices.Contains((catalogId, choiceId)))));
                byRow.Add(items.Where(item => item.NumberValue is not null).ToDictionary(item => item.FieldId));
            }
        }

        var values = MaterializeGroup(recordId, capture.Top, capture.Plan.Questions, byRow);
        if (capture.Plan.Block is { } repeated && byRow.Count > 0)
            values.Add(FormRecordValue.ForRows(recordId, repeated.FieldId, byRow.Count));

        return (values, rows);
    }

    private static Result<bool> IsVisible(IReadOnlyList<FormLogicCondition>? conditions, Dictionary<Guid, FormQuestionType> previous,
        Dictionary<Guid, StructuredCapturedValue> captured, HashSet<Guid> files)
    {
        if (conditions is null) return true;
        for (var index = 0; index < conditions.Count; index++)
        {
            var source = conditions[index];
            if (!previous.TryGetValue(source.FieldId, out var type)) return FormRecordErrors.InvalidResponse;
            var condition = FormRecordCondition.Create(index, source.FieldId, type, source.Operator, source.Values);
            if (condition.IsFailure) return FormRecordErrors.InvalidResponse;
            var values = ConditionValues(captured.GetValueOrDefault(source.FieldId));
            if (!FormConditionEvaluator.Matches(condition.Value, values, files.Contains(source.FieldId)))
                return false;
        }

        return true;
    }

    private static IReadOnlyList<FormRecordConditionValue> ConditionValues(StructuredCapturedValue? value)
    {
        if (value is null) return [];
        if (value.Choices is { Count: > 0 } choices)
            return [.. choices.Where(choice => choice is not null).Select(choice => new FormRecordConditionValue(ChoiceId: choice.ChoiceId))];
        if (value.Email is { } email) return [new FormRecordConditionValue(email.Value)];
        if (string.IsNullOrWhiteSpace(value.Text) && value.Number is null && value.Date is null && value.Bool is null) return [];
        return [new FormRecordConditionValue(value.Text?.Trim(), value.Number, value.Date, value.Bool)];
    }

    private static Result<IReadOnlyList<Dictionary<Guid, StructuredCapturedValue>>> PrepareRows(
        StructuredCapturedRows? incoming, FormDraftQuestion? block, IReadOnlyList<FormDraftQuestion> children, int maxRows)
    {
        if (block?.Rows is not { } range)
            return incoming is null
                ? Result.Success<IReadOnlyList<Dictionary<Guid, StructuredCapturedValue>>>([])
                : FormRecordErrors.RowsInvalid;

        if (incoming is not null && (incoming.BlockFieldId != block.FieldId || incoming.Items is null)) return FormRecordErrors.RowsInvalid;
        var items = incoming?.Items ?? [];
        if (items.Count < range.MinRows || items.Count > Math.Min(range.MaxRows, maxRows))
            return FormRecordErrors.RowsInvalid;

        var fieldIds = children.Where(IsInput).Select(question => question.FieldId).ToHashSet();
        var rows = new List<Dictionary<Guid, StructuredCapturedValue>>(items.Count);
        foreach (var item in items)
        {
            if (item is null || CaptureMap(item, fieldIds) is not { } values) return FormRecordErrors.RowsInvalid;
            rows.Add(values);
        }

        return rows;
    }

    private static Dictionary<Guid, StructuredCapturedValue>? CaptureMap(IReadOnlyList<StructuredCapturedValue> values, HashSet<Guid> allowed)
    {
        if (values.Count > allowed.Count) return null;
        var map = new Dictionary<Guid, StructuredCapturedValue>(values.Count);
        foreach (var value in values)
        {
            if (value is null || !allowed.Contains(value.FieldId) || !map.TryAdd(value.FieldId, value)) return null;
        }

        return map;
    }

    private static List<FormRecordValue> MaterializeGroup(Guid recordId, FormRecordPreparedValues values,
        IReadOnlyList<FormDraftQuestion> questions, IReadOnlyList<Dictionary<Guid, FormRecordValue>>? rows = null)
    {
        var stored = values.ValueFactories.Select(factory => factory(recordId)).ToList();
        if (!questions.Any(question => question.Type == FormQuestionType.Calculation)) return stored;

        // La ubicación guarda varias filas numéricas en la misma pregunta, y ninguna fórmula se apoya en ella.
        var numeric = stored.Where(value => value.NumberValue is not null && value.Type != FormQuestionType.Location)
            .ToDictionary(value => value.FieldId);
        var catalogs = stored.Where(value => value.ChoiceFields is not null && value.Type == FormQuestionType.Choice)
            .ToDictionary(value => value.FieldId, value => FormSealedChoiceField.ListFromJson(value.ChoiceFields));
        foreach (var question in questions)
        {
            if (question.Type != FormQuestionType.Calculation || question.Calculation is not { } definition) continue;
            var currency = definition.Currency is { } code && CurrencyCode.Create(code) is { IsSuccess: true } parsed
                ? parsed.Value : null;
            var compiled = FormFormula.Create(0, definition.Tokens, definition.Decimals, currency);
            if (compiled.IsFailure || (definition.Currency is not null && currency is null)) continue;

            var amount = FormFormulaEvaluator.Evaluate(compiled.Value, field => numeric.GetValueOrDefault(field)?.NumberValue,
                (field, catalogField) => CatalogNumber(catalogs.GetValueOrDefault(field), catalogField),
                field => rows?.Select(row => row.GetValueOrDefault(field)?.NumberValue) ?? []);
            if (amount is not { } number) continue;

            var value = FormRecordValue.ForCalculation(recordId, question.FieldId, number, currency);
            stored.Add(value);
            numeric.Add(value.FieldId, value);
        }

        return stored;
    }

    private static decimal? CatalogNumber(IReadOnlyList<FormSealedChoiceField>? fields, Guid id)
    {
        var field = fields?.FirstOrDefault(value => value.Id == id
            && value.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber);
        if (field is null) return null;
        return field.Value.ValueKind switch
        {
            JsonValueKind.Number when field.Value.TryGetDecimal(out var number) => number,
            JsonValueKind.String when FormCatalogValueText.TryParseNumber(field.Value.GetString()!,
                field.Type == FormCatalogFieldType.WholeNumber, out var number) => number,
            _ => null,
        };
    }

    private static bool IsInput(FormDraftQuestion question) =>
        question.Type is not (FormQuestionType.Rows or FormQuestionType.Calculation);
}
