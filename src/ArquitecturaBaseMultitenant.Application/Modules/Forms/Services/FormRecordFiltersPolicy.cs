using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Decide los filtros y el orden de la planilla contra el esquema fijo del pedido (E15, B4, decisión 264 y precisiones 2 y 8), sin
/// escribir ni leer la base: cada condición sigue la gramática de <see cref="FormRecordCondition"/> sobre una pregunta del esquema, y
/// lleva en memoria las versiones en que existía (para <c>notAsked</c>); <c>received.preset</c> se resuelve en la zona de quien mira,
/// con fin exclusivo; el orden por una pregunta o un dato sellado exige que su columna ordene. Lo inválido es
/// <see cref="FormRecordFilterErrors"/>, con su campo.
/// </summary>
internal sealed class FormRecordFiltersPolicy(ITimeZoneService zones, TimeProvider clock)
{
    private const string CompaniesField = "companies";
    private const string RespondentsField = "respondents";
    private const string ReceivedField = "received";
    private const string SortField = "sort";

    /// <summary>
    /// Los filtros y el orden decididos; <paramref name="timeZoneId"/> es la zona de quien mira y hace falta solo con un
    /// <c>received.preset</c>.
    /// </summary>
    public Result<FormRecordQuery> Decide(FormRecordSchema schema, FormRecordFiltersInput? filters, string? sort,
        Guid? sortFieldId, Guid? sortCatalogFieldId, string? timeZoneId)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var conditions = DecideConditions(schema, filters?.Conditions);
        if (conditions.IsFailure) return conditions.Error;
        var companies = DecideCompanies(filters?.Companies);
        if (companies.IsFailure) return companies.Error;
        var respondents = DecideRespondents(filters?.Respondents);
        if (respondents.IsFailure) return respondents.Error;
        var received = DecideReceived(filters?.Received, timeZoneId);
        if (received.IsFailure) return received.Error;
        var order = DecideSort(schema, sort, sortFieldId, sortCatalogFieldId);
        if (order.IsFailure) return order.Error;
        if (filters?.State is { } states && (states.Count > (int)FormRecordState.Superseded
            || states.Any(state => !Enum.IsDefined(state) || state == FormRecordState.Superseded)))
            return FormRecordFilterErrors.FieldInvalid("state");

        return new FormRecordQuery(
            schema.DefinitionId,
            schema.VersionIds,
            DecideSearch(schema, filters?.Search),
            DecideVersions(schema, filters?.Versions),
            companies.Value.Ids,
            companies.Value.WithoutCompany,
            respondents.Value.Members,
            respondents.Value.Contacts,
            received.Value.FromUtc,
            received.Value.ToUtc,
            conditions.Value,
            order.Value)
        {
            Channels = filters?.Channel ?? [],
            States = filters?.State ?? [],
            UnresolvedActions = filters?.UnresolvedActions,
        };
    }

    /// <summary>
    /// Las dimensiones pedidas a las facetas, sin repetir y en su orden (E15, B6): <c>company</c>, <c>respondent</c>,
    /// <c>version</c>, <c>received</c> o <c>field:&lt;id&gt;</c> de una pregunta del esquema; lo demás, también una pregunta de otro
    /// formulario, es <see cref="FormRecordFilterErrors"/> en <paramref name="field"/>.
    /// </summary>
    public static Result<IReadOnlyList<FormRecordFacetDimension>> DecideDimensions(FormRecordSchema schema,
        IReadOnlyList<string?>? keys, string field)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var decided = new List<FormRecordFacetDimension>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var key in keys ?? [])
        {
            if (DecideDimension(schema, key) is not { } dimension) return FormRecordFilterErrors.FieldInvalid(field);
            if (seen.Add(dimension.Key)) decided.Add(dimension);
        }

        return decided;
    }

    /// <summary>Los rangos de «Recibida» (hoy, los últimos siete días y este mes) en la zona de quien mira, con fin exclusivo.</summary>
    public FormRecordReceivedRanges ReceivedRanges(string timeZoneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZoneId);
        return new FormRecordReceivedRanges(PresetRange(FormRecordReceivedPreset.Today, timeZoneId),
            PresetRange(FormRecordReceivedPreset.Last7Days, timeZoneId), PresetRange(FormRecordReceivedPreset.ThisMonth, timeZoneId));
    }

    private static FormRecordFacetDimension? DecideDimension(FormRecordSchema schema, string? key)
    {
        var name = key?.Trim();
        if (string.Equals(name, FormRecordFacetKeys.Company, StringComparison.OrdinalIgnoreCase))
            return new FormRecordFacetDimension(FormRecordFacetKeys.Company, FormRecordFacetKind.Company);
        if (string.Equals(name, FormRecordFacetKeys.Respondent, StringComparison.OrdinalIgnoreCase))
            return new FormRecordFacetDimension(FormRecordFacetKeys.Respondent, FormRecordFacetKind.Respondent);
        if (string.Equals(name, FormRecordFacetKeys.Version, StringComparison.OrdinalIgnoreCase))
            return new FormRecordFacetDimension(FormRecordFacetKeys.Version, FormRecordFacetKind.Version);
        if (string.Equals(name, FormRecordFacetKeys.Received, StringComparison.OrdinalIgnoreCase))
            return new FormRecordFacetDimension(FormRecordFacetKeys.Received, FormRecordFacetKind.Received);
        if (string.Equals(name, FormRecordFacetKeys.Channel, StringComparison.OrdinalIgnoreCase))
            return new FormRecordFacetDimension(FormRecordFacetKeys.Channel, FormRecordFacetKind.Channel);
        if (name is null || !name.StartsWith(FormRecordFacetKeys.FieldPrefix, StringComparison.OrdinalIgnoreCase)
            || !FormConditionOperators.TryParseId(name[FormRecordFacetKeys.FieldPrefix.Length..], out var fieldId)
            || !schema.QuestionsById.TryGetValue(fieldId, out var question)
            || question.Type is FormQuestionType.Photo or FormQuestionType.Document or FormQuestionType.Rows)
        {
            return null;
        }

        return new FormRecordFacetDimension(FormRecordColumnsBuilder.QuestionColumnKey(fieldId), FormRecordFacetKind.Field, question);
    }

    /// <summary>
    /// La búsqueda mira solo los textos largos: las preguntas «Texto largo» de cualquier versión fija, también las que después se
    /// quitaron (E15, B12).
    /// </summary>
    private static FormRecordSearch? DecideSearch(FormRecordSchema schema, string? search)
    {
        if (string.IsNullOrWhiteSpace(search)) return null;

        var fields = new HashSet<Guid>();
        var itemFields = new HashSet<Guid>();
        foreach (var question in schema.Questions.Where(question => question.Type == FormQuestionType.LongText))
            (question.RowsOf is null ? fields : itemFields).Add(question.FieldId);

        return new FormRecordSearch(search.Trim(), fields) { ItemFieldIds = itemFields };
    }

    /// <summary>Las versiones elegidas en «Versión», entre las fijas del pedido; un número que no existe no trae respuestas.</summary>
    private static HashSet<Guid>? DecideVersions(FormRecordSchema schema, IReadOnlyList<int>? versions)
    {
        if (versions is not { Count: > 0 }) return null;
        var ids = new HashSet<Guid>();
        foreach (var number in versions)
        {
            if (schema.VersionIdsByNumber.TryGetValue(number, out var id)) ids.Add(id);
        }

        return ids;
    }

    private static Result<IReadOnlyList<FormRecordConditionFilter>> DecideConditions(FormRecordSchema schema,
        IReadOnlyList<FormRecordConditionInput?>? inputs)
    {
        var created = FormRecordCondition.CreateMany(inputs,
            fieldId => schema.QuestionsById.TryGetValue(fieldId, out var question) ? question.Type : null);
        if (created.IsFailure) return created.Error;

        return created.Value.Select(condition =>
        {
            var question = schema.QuestionsById[condition.FieldId];
            return new FormRecordConditionFilter(condition, question.AskedInVersionIds) { RowsOf = question.RowsOf };
        }).ToArray();
    }

    internal static Result<(HashSet<Guid> Ids, bool WithoutCompany)> DecideCompanies(IReadOnlyList<string>? companies)
    {
        var ids = new HashSet<Guid>();
        var withoutCompany = false;
        foreach (var company in companies ?? [])
        {
            if (string.Equals(company, FormRecordFiltersInput.WithoutCompany, StringComparison.Ordinal)) withoutCompany = true;
            else if (FormConditionOperators.TryParseId(company, out var id)) ids.Add(id);
            else return FormRecordFilterErrors.FieldInvalid(CompaniesField);
        }

        return (ids, withoutCompany);
    }

    internal static Result<(HashSet<Guid> Members, HashSet<Guid> Contacts)> DecideRespondents(
        IReadOnlyList<FormRecordRespondentInput?>? respondents, string field = RespondentsField)
    {
        var members = new HashSet<Guid>();
        var contacts = new HashSet<Guid>();
        foreach (var respondent in respondents ?? [])
        {
            var target = respondent?.Kind switch
            {
                FormRespondentKind.Member => members,
                FormRespondentKind.Contact => contacts,
                _ => null,
            };
            if (target is null || respondent!.Id is not { } id || id == Guid.Empty)
                return FormRecordFilterErrors.FieldInvalid(field);
            target.Add(id);
        }

        return (members, contacts);
    }

    internal Result<(DateTime? FromUtc, DateTime? ToUtc)> DecideReceived(FormRecordReceivedInput? received, string? timeZoneId)
    {
        if (received is null) return (null, null);
        if (received.Preset is { } preset)
        {
            if (received.FromUtc is not null || received.ToUtc is not null || string.IsNullOrWhiteSpace(timeZoneId))
                return FormRecordFilterErrors.FieldInvalid(ReceivedField);
            return ResolvePreset(preset, timeZoneId);
        }

        var (fromUtc, toUtc) = (received.FromUtc, received.ToUtc);
        if ((fromUtc is null && toUtc is null)
            || fromUtc is { Kind: not DateTimeKind.Utc }
            || toUtc is { Kind: not DateTimeKind.Utc }
            || (fromUtc is { } from && toUtc is { } to && from >= to))
        {
            return FormRecordFilterErrors.FieldInvalid(ReceivedField);
        }

        return (fromUtc, toUtc);
    }

    private Result<(DateTime? FromUtc, DateTime? ToUtc)> ResolvePreset(FormRecordReceivedPreset preset, string timeZoneId)
    {
        if (!Enum.IsDefined(preset)) return FormRecordFilterErrors.FieldInvalid(ReceivedField);
        var range = PresetRange(preset, timeZoneId);
        return (range.FromUtc, range.ToUtc);
    }

    /// <summary>Hoy, los últimos siete días (hoy incluido) o este mes en la zona de quien mira, con fin exclusivo.</summary>
    private FormRecordReceivedRange PresetRange(FormRecordReceivedPreset preset, string timeZoneId)
    {
        var today = DateOnly.FromDateTime(zones.ConvertToLocal(clock.GetUtcNow().UtcDateTime, timeZoneId));
        var (first, next) = preset switch
        {
            FormRecordReceivedPreset.Today => (today, today.AddDays(1)),
            FormRecordReceivedPreset.Last7Days => (today.AddDays(-6), today.AddDays(1)),
            _ => (new DateOnly(today.Year, today.Month, 1), new DateOnly(today.Year, today.Month, 1).AddMonths(1)),
        };

        return new FormRecordReceivedRange(zones.GetDayRangeUtc(first, timeZoneId).StartUtc, zones.GetDayRangeUtc(next, timeZoneId).StartUtc);
    }

    private static Result<FormRecordSort> DecideSort(FormRecordSchema schema, string? sort, Guid? sortFieldId, Guid? sortCatalogFieldId)
    {
        if (SortDescriptor.Parse(sort) is not { } descriptor) return FormRecordSort.Default;
        var descending = descriptor.Descending;
        // El validador del pedido admite el nombre sin distinguir mayúsculas, como la regla común de orden.
        var field = SearchFormRecordsRequest.SortableFields
            .FirstOrDefault(name => string.Equals(name, descriptor.Field, StringComparison.OrdinalIgnoreCase));
        return field switch
        {
            FormRecordSortFields.Number => new FormRecordSort(FormRecordSortKey.Number, descending),
            FormRecordSortFields.SubmittedAtUtc => new FormRecordSort(FormRecordSortKey.SubmittedAtUtc, descending),
            FormRecordSortFields.RespondentKind => new FormRecordSort(FormRecordSortKey.RespondentKind, descending),
            FormRecordSortFields.Channel => new FormRecordSort(FormRecordSortKey.Channel, descending),
            FormRecordSortFields.State => new FormRecordSort(FormRecordSortKey.State, descending),
            FormRecordSortFields.Corrected => new FormRecordSort(FormRecordSortKey.Corrected, descending),
            FormRecordSortFields.UnresolvedActions => new FormRecordSort(FormRecordSortKey.UnresolvedActions, descending),
            FormRecordSortFields.Field => DecideFieldSort(schema, descending, sortFieldId),
            FormRecordSortFields.CatalogField => DecideCatalogFieldSort(schema, descending, sortFieldId, sortCatalogFieldId),
            _ => FormRecordFilterErrors.FieldInvalid(SortField),
        };
    }

    private static Result<FormRecordSort> DecideFieldSort(FormRecordSchema schema, bool descending, Guid? fieldId)
    {
        if (fieldId is not { } id || !schema.QuestionsById.TryGetValue(id, out var question) || !question.Sortable)
            return FormRecordFilterErrors.FieldInvalid(SortField);

        var valueType = question.Type switch
        {
            FormQuestionType.Number or FormQuestionType.Calculation => FormRecordSortValueType.Number,
            FormQuestionType.Date => FormRecordSortValueType.Date,
            FormQuestionType.YesNo => FormRecordSortValueType.Bool,
            _ => FormRecordSortValueType.Text,
        };
        return new FormRecordSort(FormRecordSortKey.Field, descending, id, ValueType: valueType);
    }

    /// <summary>Un dato sellado compara su valor con su tipo: un número como número; una fecha ISO, un sí o no y un texto, como texto.</summary>
    private static Result<FormRecordSort> DecideCatalogFieldSort(FormRecordSchema schema, bool descending, Guid? fieldId,
        Guid? catalogFieldId)
    {
        if (fieldId is not { } id || catalogFieldId is not { } catalogId
            || !schema.SubcolumnsById.TryGetValue((id, catalogId), out var subcolumn) || !subcolumn.Sortable)
        {
            return FormRecordFilterErrors.FieldInvalid(SortField);
        }

        var valueType = subcolumn.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber
            ? FormRecordSortValueType.Number
            : FormRecordSortValueType.Text;
        return new FormRecordSort(FormRecordSortKey.CatalogField, descending, id, catalogId, valueType);
    }
}
