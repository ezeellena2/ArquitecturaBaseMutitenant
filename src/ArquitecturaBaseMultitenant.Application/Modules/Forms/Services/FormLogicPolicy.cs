using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.ReferenceData;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Lee la forma HTTP del borrador y comprueba sus referencias que necesitan datos de la organización.</summary>
internal sealed class FormLogicPolicy(ICurrencyCatalog currencies, IFormCatalogRepository catalogs, IFormCatalogReader catalogReader,
    IMemberDirectoryReader members, IStructuredContactSource contacts)
{
    public Task LockCatalogsAsync(IReadOnlyList<Guid> ids, bool withSources, CancellationToken ct) => withSources
        ? catalogs.LockAllWithSourcesAsync(ids, ct)
        : catalogs.LockAsync(ids, ct);

    public static Result<IReadOnlyList<FormLogicCondition>?> ReadConditions(int index,
        IReadOnlyList<FormLogicConditionInput>? input)
    {
        if (input is not { Count: > 0 }) return Result.Success<IReadOnlyList<FormLogicCondition>?>(null);
        if (input.Count > FormDraftLogic.MaxConditions) return FormDraftErrors.ConditionInvalid(index, FormDraftLogic.MaxConditions);
        var conditions = new List<FormLogicCondition>(input.Count);
        for (var position = 0; position < input.Count; position++)
        {
            if (input[position] is not { FieldId: { } id, Operator: { } op, Values: { } values }
                || values.Any(value => value is null))
                return FormDraftErrors.ConditionInvalid(index, position);
            conditions.Add(new FormLogicCondition(id, op, values));
        }
        return Result.Success<IReadOnlyList<FormLogicCondition>?>(conditions);
    }

    public static Result<FormCalculation?> ReadCalculation(int index, FormCalculationInput? input)
    {
        if (input is null) return Result.Success<FormCalculation?>(null);
        if (input.Tokens is null || input.Decimals is not { } decimals) return FormDraftErrors.FormulaInvalid(index);
        string? currency = null;
        if (input.Currency is not null)
        {
            var parsed = CurrencyCode.Create(input.Currency);
            if (parsed.IsFailure) return FormDraftErrors.FormulaInvalid(index);
            currency = parsed.Value.Value;
        }

        var tokens = new List<FormFormulaToken>(input.Tokens.Count);
        foreach (var token in input.Tokens)
        {
            var parsed = ReadToken(token);
            if (parsed is null) return FormDraftErrors.FormulaInvalid(index);
            tokens.Add(parsed);
        }

        // En el chequeo puro todavía no se consultó el catálogo. El monto se guarda con sus decimales oficiales.
        return new FormCalculation(tokens, currency, currency is null ? decimals : 0);
    }

    public async Task<Result<IReadOnlyList<FormDraftQuestionInput>>> SealCurrenciesAsync(
        IReadOnlyList<FormDraftQuestionInput> questions, FormDraft? previousDraft, CancellationToken ct)
    {
        if (!questions.Any(question => question.Calculation?.Currency is not null))
            return Result.Success(questions);

        var minorUnitsByCode = new Dictionary<string, int>(StringComparer.Ordinal);
        var previousById = (previousDraft?.Questions ?? []).ToDictionary(question => question.FieldId);
        var sealedQuestions = questions.ToArray();
        for (var index = 0; index < sealedQuestions.Length; index++)
        {
            var question = sealedQuestions[index];
            if (question.Calculation is not { Currency: { } currency } calculation) continue;
            if (question.FieldId is { } id && previousById.GetValueOrDefault(id)?.Calculation is { } previous
                && previous.Currency == currency)
            {
                sealedQuestions[index] = question with { Calculation = calculation with { Decimals = previous.Decimals } };
                continue;
            }
            if (!minorUnitsByCode.TryGetValue(currency, out var minorUnits))
            {
                if (await currencies.FindAsync(currency, ct) is not { IsEnabled: true, MinorUnits: >= 0 and <= FormCatalogItem.MaxDecimalDigits } entry)
                    return FormDraftErrors.FormulaInvalid(index);
                minorUnitsByCode[currency] = minorUnits = entry.MinorUnits.Value;
            }
            sealedQuestions[index] = question with { Calculation = calculation with { Decimals = minorUnits } };
        }

        return Result.Success<IReadOnlyList<FormDraftQuestionInput>>(sealedQuestions);
    }

    public async Task<Error?> CheckCatalogReferencesAsync(FormDraft draft, FormDraft? previousDraft,
        Func<CancellationToken, Task<bool>> canReadCatalogs, CancellationToken ct)
    {
        var issues = await FindCatalogIssuesAsync(draft, previousDraft, canReadCatalogs, ct);
        return issues.Count == 0 ? null : issues[0].Error;
    }

    public Task<IReadOnlyList<FormDraftLogicIssue>> FindCatalogPublicationIssuesAsync(FormDraft draft, CancellationToken ct) =>
        FindCatalogIssuesAsync(draft, previousDraft: null, canReadCatalogs: null, ct);

    private async Task<IReadOnlyList<FormDraftLogicIssue>> FindCatalogIssuesAsync(FormDraft draft, FormDraft? previousDraft,
        Func<CancellationToken, Task<bool>>? canReadCatalogs, CancellationToken ct)
    {
        var readingMatches = (draft.Reading?.Fields ?? []).Select((field, index) => (Field: field, Index: index))
            .Where(row => row.Field.CatalogMatch is { CatalogFieldId: not null }).ToArray();
        if (readingMatches.Length == 0 && !draft.Questions.Any(question => question.VisibleIf is { Count: > 0 }
            || question.Calculation?.Tokens.Any(token => token.Kind == FormFormulaTokenKind.CatalogField) == true))
            return [];

        var sources = draft.Questions.ToDictionary(question => question.FieldId);
        var conditions = CatalogConditions(draft.Questions, sources);
        var fields = CatalogFields(draft.Questions, sources);
        var catalogIds = conditions.Select(condition => condition.CatalogId).Concat(fields.Select(field => field.CatalogId))
            .Concat(readingMatches.Select(row => row.Field.CatalogMatch!.CatalogId)).Distinct().ToArray();
        if (catalogIds.Length == 0) return [];
        var previousByQuestion = (previousDraft?.Questions ?? []).ToDictionary(question => question.FieldId);
        CatalogCondition[] changedConditions = [.. conditions.Select(condition => condition with
        {
            Options = [.. condition.Options.Where(id => !UsedByPrevious(condition, id, previousByQuestion))],
        }).Where(condition => condition.Options.Length > 0)];
        var changedFields = fields.Where(field => !FieldUsedByPrevious(field, previousByQuestion)).ToArray();
        var previousMatches = (previousDraft?.Reading?.Fields ?? []).ToDictionary(field => field.FieldId, field => field.CatalogMatch);
        var changedMatches = readingMatches.Where(row => previousMatches.GetValueOrDefault(row.Field.FieldId) != row.Field.CatalogMatch).ToArray();
        if (canReadCatalogs is not null && (changedConditions.Length > 0 || changedFields.Length > 0 || changedMatches.Length > 0) && !await canReadCatalogs(ct))
            return [.. changedConditions.Select(InvalidOption), .. changedFields.Select(InvalidField), .. changedMatches.Select(InvalidReading)];

        var optionIds = conditions.SelectMany(condition => condition.Options).Distinct().ToArray();
        var byCatalog = (await catalogReader.ListLogicReferencesAsync(catalogIds, optionIds, ct)).ToDictionary(catalog => catalog.Id);
        // Una condición que no cambió y cuya pregunta de origen pasó a otro catálogo a mano queda como referencia rota: se
        // guarda y la frena publicar, que valida las opciones de ese catálogo. Contactos y Miembros no se validan al publicar.
        if (canReadCatalogs is not null)
            conditions = [.. conditions.Where(condition => !(byCatalog.GetValueOrDefault(condition.CatalogId)?.Source == FormCatalogSource.Manual
                && KeptAfterCatalogChange(condition, previousByQuestion)))];
        var optionIssues = await FindCatalogOptionIssuesAsync(conditions, changedConditions, byCatalog,
            previousByQuestion, publishing: canReadCatalogs is null, ct);
        var missingMatches = changedMatches.Where(row => row.Field.CatalogMatch is { } match
            && byCatalog.GetValueOrDefault(match.CatalogId)?.Fields.Any(field => field.Id == match.CatalogFieldId && field.IsActive) != true);
        return [.. optionIssues, .. FindCatalogFieldIssues(fields, byCatalog, previousByQuestion).DistinctBy(issue => issue.QuestionIndex),
            .. missingMatches.Select(InvalidReading)];

        FormDraftLogicIssue InvalidReading((FormReadingField Field, int Index) row)
        {
            var questionIndex = draft.Questions.Select((question, index) => (question.FieldId, Index: index))
                .First(question => question.FieldId == row.Field.FieldId).Index;
            return new(questionIndex, FormDraftErrors.ReadingInvalid($"reading.fields.{row.Index}.catalogMatch"));
        }
    }

    private static IEnumerable<FormDraftLogicIssue> FindCatalogFieldIssues(IReadOnlyList<CatalogFieldReference> fields,
        IReadOnlyDictionary<Guid, FormCatalogLogicRow> byCatalog, IReadOnlyDictionary<Guid, FormDraftQuestion> previousByQuestion)
    {
        foreach (var field in fields)
        {
            var catalog = byCatalog.GetValueOrDefault(field.CatalogId);
            if (catalog?.Fields.Any(candidate => candidate.Id == field.CatalogFieldId && candidate.IsActive
                && candidate.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber) == true)
                continue;
            if (!FieldUsedByPrevious(field, previousByQuestion)) yield return InvalidField(field);
        }
    }

    private async Task<IReadOnlyList<FormDraftLogicIssue>> FindCatalogOptionIssuesAsync(IReadOnlyList<CatalogCondition> conditions,
        IReadOnlyList<CatalogCondition> changed, Dictionary<Guid, FormCatalogLogicRow> byCatalog,
        IReadOnlyDictionary<Guid, FormDraftQuestion> previous, bool publishing, CancellationToken ct)
    {
        // Las opciones dinámicas se seleccionan para cada destinatario. Al publicar se valida la oferta del canal, no el
        // acceso del editor a cada persona. Al guardar solo se comprueban las referencias dinámicas nuevas o cambiadas.
        Guid[] OfSource(FormCatalogSource source) =>
            [.. changed
                .Where(condition => byCatalog.GetValueOrDefault(condition.CatalogId)?.Source == source)
                .SelectMany(condition => condition.Options).Distinct()];
        var contactIds = publishing ? [] : OfSource(FormCatalogSource.Contacts);
        var contactOptions = contactIds.Length == 0 || await contacts.IsRestrictedForCurrentUserAsync(ct)
            ? null : await contacts.ListNamesByIdAsync(contactIds, ct);
        var memberIds = publishing ? [] : OfSource(FormCatalogSource.Members);
        var memberOptions = memberIds.Length == 0 ? null : (await members.ListAsync(
            new MemberDirectoryQuery(memberIds.Length) { IncludedMemberIds = memberIds }, ct)).Rows.Select(member => member.MemberId).ToHashSet();

        var issues = new List<FormDraftLogicIssue>();
        foreach (var condition in conditions)
        {
            if (!byCatalog.TryGetValue(condition.CatalogId, out var catalog))
            {
                issues.Add(InvalidOption(condition));
                continue;
            }
            var invalid = catalog.Source switch
            {
                FormCatalogSource.Contacts => !publishing && condition.Options.Any(id =>
                    !UsedByPrevious(condition, id, previous) && contactOptions?.ContainsKey(id) != true),
                FormCatalogSource.Members => !publishing && condition.Options.Any(id =>
                    !UsedByPrevious(condition, id, previous) && memberOptions?.Contains(id) != true),
                _ => condition.Options.Any(id => !catalog.OptionStates.TryGetValue(id, out var active)
                    || !active && !UsedByPrevious(condition, id, previous)),
            };
            if (invalid) issues.Add(InvalidOption(condition));
        }
        return issues;
    }

    private static FormDraftLogicIssue InvalidOption(CatalogCondition condition) => new(condition.Index,
        FormDraftErrors.ConditionInvalid(condition.Index, condition.Position), condition.Position);

    private static FormDraftLogicIssue InvalidField(CatalogFieldReference field) =>
        new(field.Index, FormDraftErrors.FormulaInvalid(field.Index));

    private static bool FieldUsedByPrevious(CatalogFieldReference field, IReadOnlyDictionary<Guid, FormDraftQuestion> previous) =>
        previous.TryGetValue(field.CalculationId, out var calculation) && previous.TryGetValue(field.SourceId, out var source)
        && source.CatalogId == field.CatalogId && calculation.Calculation?.Tokens.Any(token => token.Kind == FormFormulaTokenKind.CatalogField
            && token.FieldId == field.SourceId && token.CatalogFieldId == field.CatalogFieldId) == true;

    private static bool UsedByPrevious(CatalogCondition condition, Guid optionId,
        IReadOnlyDictionary<Guid, FormDraftQuestion> previous) =>
        previous.TryGetValue(condition.SourceId, out var previousSource) && previousSource.CatalogId == condition.CatalogId
        && previous.TryGetValue(condition.QuestionId, out var previousQuestion)
        && previousQuestion.VisibleIf?.Any(old => old.FieldId == condition.SourceId && old.Operator == condition.Operator
            && old.Values.Any(value => FormConditionOperators.TryParseId(value, out var id) && id == optionId)) == true;

    private static bool KeptAfterCatalogChange(CatalogCondition condition, Dictionary<Guid, FormDraftQuestion> previous) =>
        previous.TryGetValue(condition.SourceId, out var previousSource) && previousSource.CatalogId != condition.CatalogId
        && previous.TryGetValue(condition.QuestionId, out var previousQuestion)
        && previousQuestion.VisibleIf?.Any(old => old.FieldId == condition.SourceId && old.Operator == condition.Operator
            && old.Values.Select(value => FormConditionOperators.TryParseId(value, out var id) ? id : Guid.Empty)
                .Where(id => id != Guid.Empty).SequenceEqual(condition.Options)) == true;

    private static List<CatalogCondition> CatalogConditions(IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, FormDraftQuestion> sources)
    {
        var conditions = new List<CatalogCondition>();
        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            var visibleIf = question.VisibleIf ?? [];
            for (var position = 0; position < visibleIf.Count; position++)
            {
                var condition = visibleIf[position];
                if (condition.Operator is not (FormConditionOperators.In or FormConditionOperators.AnyOf)
                    || sources.GetValueOrDefault(condition.FieldId)?.CatalogId is not { } catalogId)
                    continue;
                var options = condition.Values.Select(value => FormConditionOperators.TryParseId(value, out var id) ? id : Guid.Empty)
                    .Where(id => id != Guid.Empty).ToArray();
                if (options.Length > 0)
                    conditions.Add(new CatalogCondition(index, position, question.FieldId, condition.FieldId, catalogId, condition.Operator, options));
            }
        }
        return conditions;
    }

    private static List<CatalogFieldReference> CatalogFields(IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, FormDraftQuestion> sources)
    {
        var fields = new List<CatalogFieldReference>();
        for (var index = 0; index < questions.Count; index++)
        {
            var question = questions[index];
            foreach (var token in question.Calculation?.Tokens ?? [])
                if (token is { Kind: FormFormulaTokenKind.CatalogField, FieldId: { } source, CatalogFieldId: { } field }
                    && sources.GetValueOrDefault(source)?.CatalogId is { } catalogId)
                    fields.Add(new CatalogFieldReference(index, question.FieldId, source, catalogId, field));
        }
        return fields;
    }

    public static FormCalculationInput? DescribeCalculation(FormCalculation? calculation) => calculation is null
        ? null : new FormCalculationInput([.. calculation.Tokens.Select(DescribeToken)], calculation.Currency, calculation.Decimals);

    private static FormFormulaToken? ReadToken(FormFormulaTokenInput? token)
    {
        if (token is null) return null;
        var kind = WireKind(token.Kind);
        var operation = WireOperation(token.Op);
        decimal? number = null;
        if (token.Value is { } value)
        {
            if (!FormCatalogValueText.TryParseNumber(value, wholeNumber: false, out var parsed)) return null;
            number = parsed;
        }
        return kind is { } found && (token.Op is null || operation is not null)
            ? new FormFormulaToken(found, number, token.FieldId, token.CatalogFieldId, operation)
            : null;
    }

    private static FormFormulaTokenInput DescribeToken(FormFormulaToken token) => new(
        token.Kind switch
        {
            FormFormulaTokenKind.Number => "number",
            FormFormulaTokenKind.Question => "question",
            FormFormulaTokenKind.CatalogField => "catalogField",
            FormFormulaTokenKind.RowSum => "rowSum",
            FormFormulaTokenKind.Operator => "op",
            FormFormulaTokenKind.Open => "open",
            FormFormulaTokenKind.Close => "close",
            _ => throw new InvalidOperationException("Unknown formula token."),
        },
        token.Number is { } number ? FormCatalogValueText.Number(number) : null, token.FieldId, token.CatalogFieldId,
        token.Operator switch
        {
            FormFormulaOperator.Add => "+",
            FormFormulaOperator.Subtract => "-",
            FormFormulaOperator.Multiply => "*",
            FormFormulaOperator.Divide => "/",
            _ => null,
        });

    private static FormFormulaTokenKind? WireKind(string? kind) => kind switch
    {
        "number" => FormFormulaTokenKind.Number,
        "question" => FormFormulaTokenKind.Question,
        "catalogField" => FormFormulaTokenKind.CatalogField,
        "rowSum" => FormFormulaTokenKind.RowSum,
        "op" => FormFormulaTokenKind.Operator,
        "open" => FormFormulaTokenKind.Open,
        "close" => FormFormulaTokenKind.Close,
        _ => null,
    };

    private static FormFormulaOperator? WireOperation(string? op) => op switch
    {
        "+" => FormFormulaOperator.Add,
        "-" => FormFormulaOperator.Subtract,
        "*" => FormFormulaOperator.Multiply,
        "/" => FormFormulaOperator.Divide,
        _ => null,
    };

    private sealed record CatalogCondition(int Index, int Position, Guid QuestionId, Guid SourceId, Guid CatalogId,
        string Operator, Guid[] Options);

    private sealed record CatalogFieldReference(int Index, Guid CalculationId, Guid SourceId, Guid CatalogId, Guid CatalogFieldId);
}
