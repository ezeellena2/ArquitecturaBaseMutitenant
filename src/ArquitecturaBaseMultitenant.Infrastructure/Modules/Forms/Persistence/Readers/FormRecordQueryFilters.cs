using System.Linq.Expressions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// La única función de filtros y orden de las respuestas de un formulario (E15, B4, decisión 264 y precisión 2): la usan la planilla,
/// los conteos, la navegación, el Excel y el tablero. <see cref="Filter"/> parte de las respuestas del formulario en las versiones
/// fijas del pedido y suma cada filtro de <see cref="FormRecordQuery"/> en SQL; <see cref="Order"/> pone el orden con la regla común
/// (<c>ApplySort</c>): lo vacío al final en los dos sentidos y, con el mismo valor, <c>-submittedAtUtc</c> y después <c>Id</c>.
/// <c>answered</c>, <c>unanswered</c> y <c>notAsked</c> dicen lo mismo que <see cref="FormRecordCondition.Matches"/> en memoria:
/// las versiones que tienen cada pregunta llegan decididas en la condición, y cero o <c>false</c> son una respuesta (tienen fila).
/// Nada trae las respuestas a memoria ni arma un <c>CASE</c> por versión.
/// </summary>
internal static class FormRecordQueryFilters
{
    // Las claves del valor de una pregunta o de un dato sellado, según su tipo (FormRecordSortValueType): no viajan en el pedido.
    private const string TextKey = "answerText";
    private const string NumberKey = "answerNumber";
    private const string DateKey = "answerDate";
    private const string BoolKey = "answerBool";

    private static readonly SortMap<FormRecordSortRow> Sort = new()
    {
        [FormRecordSortFields.Number] = row => row.Record.Number,
        [FormRecordSortFields.SubmittedAtUtc] = row => row.Record.SubmittedAtUtc,
        [FormRecordSortFields.RespondentKind] = row => row.Record.RespondentKind,
        [FormRecordSortFields.Channel] = row => row.Record.Channel,
        [TextKey] = row => row.Text,
        [NumberKey] = row => row.Number,
        [DateKey] = row => row.Date,
        [BoolKey] = row => row.Bool,
    };

    private static readonly SortDescriptor DefaultSort = new(FormRecordSortFields.SubmittedAtUtc, Descending: true);

    private static readonly Expression<Func<FormRecordSortRow, object?>> TieBreaker = row => row.Record.Id;

    private static readonly System.Reflection.ConstructorInfo NavigationConstructor = typeof(FormRecordNavigationResponse)
        .GetConstructor([typeof(Guid?), typeof(Guid?), typeof(int), typeof(int)])!;

    /// <summary>
    /// Las respuestas del formulario en las versiones fijas del pedido, sin ningún filtro: de acá salen las opciones históricas de cada
    /// faceta (E15, B6).
    /// </summary>
    public static IQueryable<FormRecord> Records(ApplicationDbContext context, Guid tenantId, FormRecordQuery query)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(query);
        var definitionId = query.DefinitionId;
        Guid[] versionIds = [.. query.VersionIds];
        return context.Set<FormRecord>().AsNoTracking()
            .Where(record => record.TenantId == tenantId && record.DefinitionId == definitionId && versionIds.Contains(record.VersionId));
    }

    /// <summary>
    /// Las respuestas del formulario, en las versiones fijas del pedido, que cumplen todos los filtros (unidos con «y»). Con
    /// <paramref name="except"/>, una faceta cuenta sus opciones sin su propio filtro (E15, B6): la empresa, la persona, la versión, la
    /// recepción o las condiciones de esa pregunta; la búsqueda y lo demás se aplican igual.
    /// </summary>
    public static IQueryable<FormRecord> Filter(ApplicationDbContext context, Guid tenantId, FormRecordQuery query,
        FormRecordFacetDimension? except = null)
    {
        var records = Records(context, tenantId, query);
        var skipped = except?.Kind;
        if (query.FilterVersionIds is { } chosen && skipped != FormRecordFacetKind.Version)
        {
            Guid[] chosenIds = [.. chosen];
            records = records.Where(record => chosenIds.Contains(record.VersionId));
        }

        if (skipped != FormRecordFacetKind.Company) records = ByCompanies(records, query);
        if (skipped != FormRecordFacetKind.Respondent) records = ByRespondents(records, query);
        if (skipped != FormRecordFacetKind.Received)
        {
            if (query.FromUtc is { } fromUtc) records = records.Where(record => record.SubmittedAtUtc >= fromUtc);
            if (query.ToUtc is { } toUtc) records = records.Where(record => record.SubmittedAtUtc < toUtc);
        }

        if (query.Search is { } search)
        {
            // La búsqueda mira solo los textos largos del formulario, con la expresión del índice parcial
            // IX_FormRecordValues_Search_TextValue: entra por (TenantId, FieldId) y nunca recorre las respuestas de toda la organización.
            Guid[] fieldIds = [.. search.FieldIds];
            var found = Values(context, tenantId)
                .Where(value => fieldIds.Contains(value.FieldId) && value.Type == FormQuestionType.LongText)
                .ApplySearch(search.Text, value => value.TextValue)
                .Select(value => value.RecordId);
            records = records.Where(record => found.Contains(record.Id));
        }

        foreach (var condition in query.Conditions.Where(condition => condition.Condition.FieldId != except?.FieldId))
        {
            records = records.Where(Matches(context, tenantId, condition));
        }

        return records;
    }

    /// <summary>
    /// Ordena con la regla común: una pregunta compara su valor guardado (una opción, su texto sellado) y un dato sellado, su valor con
    /// su tipo (un número como número), los dos por una sola unión izquierda; <c>respondentKind</c>, por el orden de su enum.
    /// </summary>
    public static IQueryable<FormRecord> Order(this IQueryable<FormRecord> records, ApplicationDbContext context, Guid tenantId,
        FormRecordSort sort)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(sort);
        return Keyed(records, context, tenantId, sort).ApplySort(Descriptor(sort), Sort, DefaultSort, TieBreaker)
            .Select(row => row.Record);
    }

    /// <summary>
    /// Dónde queda una respuesta en la planilla con estos filtros y este orden (E15, B7, precisión 4): la anterior, la siguiente, su
    /// posición y el total, en una sola consulta con subconsultas sobre las mismas filas y la misma clave de orden que
    /// <see cref="Order"/>, sin funciones de ventana ni traer los ids. Una respuesta que los filtros dejan afuera no tiene fila.
    /// </summary>
    public static IQueryable<FormRecordNavigationResponse> Navigate(ApplicationDbContext context, Guid tenantId, FormRecordQuery query,
        Guid recordId)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = Keyed(Filter(context, tenantId, query), context, tenantId, query.Sort);
        var sort = Descriptor(query.Sort);
        var precedes = QueryableExtensions.SortPrecedes(sort, Sort, DefaultSort, TieBreaker);
        var current = Expression.Parameter(typeof(FormRecordSortRow), "current");
        var earlier = rows.Where(Relative(precedes, current, after: false));
        var later = rows.Where(Relative(precedes, current, after: true));
        var navigation = Expression.New(NavigationConstructor,
            Aggregate(nameof(Queryable.LastOrDefault), Ids(earlier, sort)),
            Aggregate(nameof(Queryable.FirstOrDefault), Ids(later, sort)),
            Expression.Add(Aggregate(nameof(Queryable.Count), earlier), Expression.Constant(1)),
            Aggregate(nameof(Queryable.Count), rows));
        return rows.Where(row => row.Record.Id == recordId)
            .Select(Expression.Lambda<Func<FormRecordSortRow, FormRecordNavigationResponse>>(navigation, current));
    }

    internal static IQueryable<FormRecordValue> Values(ApplicationDbContext context, Guid tenantId) =>
        context.Set<FormRecordValue>().AsNoTracking().Where(value => value.TenantId == tenantId);

    internal static IQueryable<FormRecordFile> Files(ApplicationDbContext context, Guid tenantId) =>
        context.Set<FormRecordFile>().AsNoTracking().Where(file => file.TenantId == tenantId);

    // Una empresa elegida o «Sin empresa» (sin ninguna): el solapamiento de arreglos usa el GIN de RespondentCompanyIds.
    private static IQueryable<FormRecord> ByCompanies(IQueryable<FormRecord> records, FormRecordQuery query)
    {
        if (!query.FiltersCompanies) return records;
        Guid[] companyIds = [.. query.CompanyIds];
        var withoutCompany = query.WithoutCompany;
        return records.Where(record => record.RespondentCompanyIds.Any(id => companyIds.Contains(id))
            || (withoutCompany && record.RespondentCompanyIds.Length == 0));
    }

    private static IQueryable<FormRecord> ByRespondents(IQueryable<FormRecord> records, FormRecordQuery query)
    {
        if (!query.FiltersRespondents) return records;
        Guid?[] memberIds = [.. query.MemberIds.Select(id => (Guid?)id)];
        Guid?[] contactIds = [.. query.ContactIds.Select(id => (Guid?)id)];
        return records.Where(record => (record.RespondentKind == FormRespondentKind.Member && memberIds.Contains(record.RespondentUserId))
            || (record.RespondentKind == FormRespondentKind.Contact && contactIds.Contains(record.RespondentContactId)));
    }

    private static Expression<Func<FormRecord, bool>> Matches(ApplicationDbContext context, Guid tenantId,
        FormRecordConditionFilter filter)
    {
        var condition = filter.Condition;
        var fieldId = condition.FieldId;
        Guid[] askedIn = [.. filter.AskedInVersionIds];

        // Una pregunta que la versión no tenía nunca se respondió.
        if (condition.Operator == FormRecordConditionOperator.NotAsked)
        {
            return record => !askedIn.Contains(record.VersionId);
        }

        IQueryable<Guid> matching;
        if (condition.QuestionType is FormQuestionType.Photo or FormQuestionType.Document)
        {
            matching = Files(context, tenantId).Where(file => file.FieldId == fieldId).Select(file => file.RecordId);
        }
        else
        {
            var answers = Values(context, tenantId).Where(value => value.FieldId == fieldId);
            if (condition.Operator is not (FormRecordConditionOperator.Answered or FormRecordConditionOperator.Unanswered))
                answers = Matching(answers, condition);
            matching = answers.Select(value => value.RecordId);
        }

        return condition.Operator == FormRecordConditionOperator.Unanswered
            ? record => !askedIn.Contains(record.VersionId) || !matching.Any(id => id == record.Id)
            : record => askedIn.Contains(record.VersionId) && matching.Any(id => id == record.Id);
    }

    // Las filas de la pregunta que cumplen el operador; en «elegir varias», alcanza con una de las opciones elegidas.
    private static IQueryable<FormRecordValue> Matching(IQueryable<FormRecordValue> answers, FormRecordCondition condition)
    {
        var number = condition.NumberValue;
        var date = condition.DateValue;
        return (condition.Operator, condition.QuestionType) switch
        {
            (FormRecordConditionOperator.Contains, _) => answers.ApplySearch(condition.TextValue, value => value.TextValue),
            (FormRecordConditionOperator.EqualTo, FormQuestionType.ShortText or FormQuestionType.LongText) =>
                EqualText(answers, condition.TextValue!),
            (FormRecordConditionOperator.EqualTo, FormQuestionType.Number) => answers.Where(value => value.NumberValue == number),
            (FormRecordConditionOperator.EqualTo, FormQuestionType.Date) => answers.Where(value => value.DateValue == date),
            (FormRecordConditionOperator.GreaterOrEqual, FormQuestionType.Number) => answers.Where(value => value.NumberValue >= number),
            (FormRecordConditionOperator.GreaterOrEqual, FormQuestionType.Date) => answers.Where(value => value.DateValue >= date),
            (FormRecordConditionOperator.LessOrEqual, FormQuestionType.Number) => answers.Where(value => value.NumberValue <= number),
            (FormRecordConditionOperator.LessOrEqual, FormQuestionType.Date) => answers.Where(value => value.DateValue <= date),
            (FormRecordConditionOperator.In, FormQuestionType.YesNo) => AnyBool(answers, condition.BoolValues),
            (FormRecordConditionOperator.In, FormQuestionType.Choice) or (FormRecordConditionOperator.AnyOf, _) =>
                AnyChoice(answers, condition.ChoiceIds),
            _ => throw new InvalidOperationException("FormRecordCondition admitted an operator its type does not have."),
        };
    }

    // Igual sin acentos, mayúsculas ni espacios a los lados, como IdentifierNormalizer.FoldDiacritics en memoria.
    private static IQueryable<FormRecordValue> EqualText(IQueryable<FormRecordValue> answers, string text)
    {
        var wanted = text.Trim().ToLowerInvariant();
        // ToLower() se traduce a lower() de PostgreSQL, como ApplySearch: la cultura del proceso no interviene.
#pragma warning disable CA1304, CA1311, CA1862
        return answers.Where(value => value.TextValue != null
            && SearchFunctions.Unaccent(value.TextValue.Trim().ToLower()) == SearchFunctions.Unaccent(wanted));
#pragma warning restore CA1304, CA1311, CA1862
    }

    private static IQueryable<FormRecordValue> AnyBool(IQueryable<FormRecordValue> answers, IReadOnlyList<bool> values)
    {
        bool?[] wanted = [.. values.Select(value => (bool?)value)];
        return answers.Where(value => wanted.Contains(value.BoolValue));
    }

    private static IQueryable<FormRecordValue> AnyChoice(IQueryable<FormRecordValue> answers, IReadOnlyList<Guid> choiceIds)
    {
        Guid?[] wanted = [.. choiceIds.Select(id => (Guid?)id)];
        return answers.Where(value => wanted.Contains(value.ChoiceId));
    }

    // El valor de la pregunta en cada respuesta: la fila 0 (una pregunta que ordena tiene una sola) por su clave primaria. Una opción
    // se compara por su texto sellado, el de cualquier versión, sin CASE.
    private static IQueryable<FormRecordSortRow> ByAnswer(IQueryable<FormRecord> records, ApplicationDbContext context, Guid tenantId,
        Guid fieldId) =>
        from record in records
        join answer in Values(context, tenantId).Where(value => value.FieldId == fieldId && value.Position == 0)
            on record.Id equals answer.RecordId into answers
        from answer in answers.DefaultIfEmpty()
        select new FormRecordSortRow
        {
            Record = record,
            Text = answer.TextValue ?? answer.ChoiceLabel,
            Number = answer.NumberValue,
            Date = answer.DateValue,
            Bool = answer.BoolValue,
        };

    // El valor sellado de un dato del catálogo en la opción elegida. "ChoiceFields" es jsonb y EF no lo recorre: la consulta
    // parametrizada solo saca la clave, y su tipo sellado decide si es un número; un valor que no lo es queda vacío.
    private static IQueryable<FormRecordSortRow> BySealedField(IQueryable<FormRecord> records, ApplicationDbContext context,
        Guid tenantId, Guid fieldId, Guid catalogFieldId)
    {
        var catalogField = catalogFieldId.ToString("D");
        var keys = context.Database.SqlQuery<FormRecordSealedKeyRow>($"""
            SELECT v."RecordId" AS "RecordId", f ->> 'value' AS "Text", CASE WHEN f ->> 'type' IN ('WholeNumber', 'DecimalNumber') AND f ->> 'value' ~ '^-?[0-9]+([.][0-9]+)?$' THEN (f ->> 'value')::numeric END AS "Number"
            FROM tenant."FormRecordValues" AS v
            CROSS JOIN LATERAL jsonb_array_elements(CASE WHEN jsonb_typeof(v."ChoiceFields") = 'array' THEN v."ChoiceFields" ELSE '[]'::jsonb END) AS f
            WHERE v."TenantId" = {tenantId} AND v."FieldId" = {fieldId} AND v."Position" = 0 AND f ->> 'id' = {catalogField}
            """);

        return from record in records
               join key in keys on record.Id equals key.RecordId into found
               from key in found.DefaultIfEmpty()
               select new FormRecordSortRow { Record = record, Text = key.Text, Number = key.Number };
    }

    // Cada respuesta con el valor por el que se ordena: el de su pregunta, su dato sellado o ninguno.
    private static IQueryable<FormRecordSortRow> Keyed(IQueryable<FormRecord> records, ApplicationDbContext context, Guid tenantId,
        FormRecordSort sort) => sort switch
        {
            { Key: FormRecordSortKey.Field, FieldId: { } fieldId } => ByAnswer(records, context, tenantId, fieldId),
            { Key: FormRecordSortKey.CatalogField, FieldId: { } fieldId, CatalogFieldId: { } catalogFieldId } =>
                BySealedField(records, context, tenantId, fieldId, catalogFieldId),
            _ => records.Select(record => new FormRecordSortRow { Record = record }),
        };

    private static SortDescriptor Descriptor(FormRecordSort sort) => new(SortField(sort), sort.Descending);

    // Las filas que van antes de la actual (o después, con after), con la parte de la consulta de afuera como parámetro.
    private static Expression<Func<FormRecordSortRow, bool>> Relative(Expression<Func<FormRecordSortRow, FormRecordSortRow, bool>> precedes,
        ParameterExpression current, bool after)
    {
        var row = Expression.Parameter(typeof(FormRecordSortRow), "row");
        var body = new ReplacingExpressionVisitor([precedes.Parameters[0], precedes.Parameters[1]], after ? [current, row] : [row, current])
            .Visit(precedes.Body);
        return Expression.Lambda<Func<FormRecordSortRow, bool>>(body, row);
    }

    private static IQueryable<Guid?> Ids(IQueryable<FormRecordSortRow> rows, SortDescriptor sort) =>
        rows.ApplySort(sort, Sort, DefaultSort, TieBreaker).Select(row => (Guid?)row.Record.Id);

    // Una subconsulta escalar dentro de la proyección: Count, FirstOrDefault o LastOrDefault sobre una consulta, sin ejecutarla.
    private static MethodCallExpression Aggregate<T>(string method, IQueryable<T> source) =>
        Expression.Call(typeof(Queryable), method, [typeof(T)], source.Expression);

    private static string SortField(FormRecordSort sort) => sort.Key switch
    {
        FormRecordSortKey.Number => FormRecordSortFields.Number,
        FormRecordSortKey.RespondentKind => FormRecordSortFields.RespondentKind,
        FormRecordSortKey.Channel => FormRecordSortFields.Channel,
        FormRecordSortKey.Field or FormRecordSortKey.CatalogField => sort.ValueType switch
        {
            FormRecordSortValueType.Number => NumberKey,
            FormRecordSortValueType.Date => DateKey,
            FormRecordSortValueType.Bool => BoolKey,
            _ => TextKey,
        },
        _ => FormRecordSortFields.SubmittedAtUtc,
    };

    /// <summary>Una respuesta con el valor por el que se ordena: el de su pregunta o su dato sellado, o ninguno.</summary>
    internal sealed class FormRecordSortRow
    {
        public FormRecord Record { get; init; } = null!;
        public string? Text { get; init; }
        public decimal? Number { get; init; }
        public DateOnly? Date { get; init; }
        public bool? Bool { get; init; }
    }

    /// <summary>El valor sellado de un dato de catálogo en la opción elegida de una respuesta, como texto y como número.</summary>
    internal sealed class FormRecordSealedKeyRow
    {
        public Guid RecordId { get; init; }
        public string? Text { get; init; }
        public decimal? Number { get; init; }
    }
}
