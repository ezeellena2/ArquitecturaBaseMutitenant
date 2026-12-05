using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Arma el tablero de respuestas (E15, B9, 57, 263 y precisión 9) con los filtros decididos de la planilla: el lector agrupa en SQL, en
/// la zona de quien mira, y acá se decide lo demás. Los períodos van desde el inicio del rango («Recibida» o la primera respuesta) hasta
/// su fin (o hoy), las semanas de lunes a domingo y todos, también los vacíos, con los últimos 366. Las tarjetas son las preguntas de
/// número y de elegir (o sí o no) de la versión activa; una fecha o un texto no tienen. Cada reparto muestra hasta seis filas, o cinco
/// y «Otras», por cantidad, la más reciente y su clave. <c>share</c> es la cantidad sobre las que contestaron la pregunta (en «Quién
/// cargó», sobre el total) y <c>sumShares</c>, la suma sobre la de esas mismas respuestas, con dos decimales <c>AwayFromZero</c> y
/// <c>null</c> sin base; los números viajan como texto decimal canónico, sin redondear, salvo el promedio, a los decimales de su
/// pregunta. Sin escribir.
/// </summary>
internal sealed class FormDashboardBuilder(IFormRecordReader reader, FormRecordRespondentResolver respondents, ITimeZoneService zones,
    TimeProvider clock)
{
    // Los valores de sí o no, como los nombra el front y los toma la condición «in» (FormRecordCondition).
    private const string YesValue = "true";
    private const string NoValue = "false";

    // Las claves de las tarjetas, como las arma el front: cuántas llegaron, cada número, cada pregunta de elegir y quién cargó.
    private const string ReceivedCard = "received";
    private const string RespondentsCard = "respondents";
    private const string NumberCardPrefix = "number:";
    private const string ChoiceCardPrefix = "choice:";

    private static readonly IReadOnlyDictionary<Guid, decimal> Empty = new Dictionary<Guid, decimal>();

    public async Task<FormDashboardResponse> BuildAsync(FormRecordSchema schema, FormRecordQuery query, FormDashboardPeriod period,
        string timeZoneId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(query);
        var numbers = NumberQuestions(schema);
        var choices = ChoiceQuestions(schema);
        Guid[] numberIds = [.. numbers.Select(question => question.FieldId)];

        // El último período es el del fin del rango (exclusivo: el del instante anterior, sin bajar del primero que existe), o el de
        // hoy si el rango sigue abierto: se leen solo los 366 que terminan ahí.
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var lastDay = LocalDay(query.ToUtc is { } toUtc && toUtc <= nowUtc ? toUtc.AddTicks(-Math.Min(1L, toUtc.Ticks)) : nowUtc,
            timeZoneId);
        var bucketsFrom = Shift(PeriodStart(lastDay, period), period, 1 - FormLimits.MaxDashboardBuckets);
        var source = await reader.ListDashboardAsync(query, new FormDashboardQuery(timeZoneId, period,
            zones.GetDayRangeUtc(bucketsFrom, timeZoneId).StartUtc, numberIds, [.. choices.Select(question => question.FieldId)]), ct);

        var counts = source.Counts;
        IReadOnlyList<DateOnly> starts = counts is { Total: > 0, FirstUtc: { } firstUtc, LastUtc: { } lastUtc }
            ? Periods(LocalDay(query.FromUtc ?? firstUtc, timeZoneId), Max(lastDay, LocalDay(lastUtc, timeZoneId)), period)
            : [];

        var options = choices.ToDictionary(question => question.FieldId, question => Shown([.. source.Options
            .Where(option => option.FieldId == question.FieldId)
            .OrderByDescending(option => option.Count).ThenByDescending(option => option.LastUtc)
            .ThenBy(option => option.Bool).ThenBy(option => option.ChoiceId)]));
        var people = Shown(source.Respondents);
        var shown = new FormDashboardShownQuery(
            [.. options.Values.SelectMany(option => option.Rows).Select(OptionKey)],
            options.Where(option => option.Value.HasOthers)
                .ToDictionary(option => option.Key, option => (IReadOnlyList<Guid>)[.. option.Value.Rows
                    .Select(row => row.ChoiceId).OfType<Guid>()]),
            [.. people.Rows.Select(person => person.Key)],
            numberIds);
        var breakdown = counts.Total == 0
            ? new FormDashboardBreakdownResponse([], [], [])
            : await reader.ListDashboardBreakdownAsync(query, shown, ct);

        var sums = SumsByKey(source.AnsweredSums.Concat(breakdown.Sums));
        var totals = source.Numbers.ToDictionary(number => number.FieldId, number => number.Sum);
        var labels = breakdown.Labels.ToDictionary(label => (label.FieldId, label.ChoiceId), label => label.Label);
        var ownLabels = OwnLabels(schema);
        var answered = source.Answered.ToDictionary(row => row.FieldId, row => row.Count);
        var others = breakdown.Others.ToDictionary(row => row.FieldId, row => row.Count);
        var buckets = source.Buckets.ToDictionary(bucket => (bucket.FieldId, bucket.Start));

        var names = await respondents.FindNamesAsync(people.Rows.Select(person => (person.Kind, person.RespondentId)), ct);
        var peopleRows = people.Rows.Select(person => Row(names.Respondent(person.Kind, person.RespondentId).Name ?? string.Empty,
            person.Count, counts.Total, numberIds, sums.GetValueOrDefault(person.Key, Empty), totals, person.Kind)).ToArray();
        var peopleOthers = people.HasOthers
            ? Row(string.Empty, counts.Total - people.Rows.Sum(person => person.Count), counts.Total, numberIds,
                numberIds.ToDictionary(id => id, id => totals.GetValueOrDefault(id)
                    - people.Rows.Sum(person => sums.GetValueOrDefault(person.Key, Empty).GetValueOrDefault(id))), totals)
            : null;

        return new FormDashboardResponse(
            period,
            counts.Total,
            [.. starts.Select(start => new FormDashboardCountBucketResponse(start, buckets.GetValueOrDefault((null, start))?.Count ?? 0))],
            [.. numbers.Select(question => NumberCard(question, source.Numbers.FirstOrDefault(number => number.FieldId == question.FieldId),
                [.. starts.Select(start => (start, buckets.GetValueOrDefault((question.FieldId, start))?.Total ?? 0m))]))],
            [.. choices.Select(question =>
            {
                var baseCount = answered.GetValueOrDefault(question.FieldId);
                var baseSums = sums.GetValueOrDefault(new FormDashboardRowKey(FieldId: question.FieldId), Empty);
                var (rows, hasOthers) = options[question.FieldId];
                return new FormDashboardChoiceCardResponse(
                    question.FieldId,
                    question.Label,
                    question.Type,
                    question.CatalogId is { } catalogId ? schema.CatalogsById.GetValueOrDefault(catalogId)?.Name : null,
                    baseCount,
                    [.. rows.Select(row => Row(OptionLabel(question, row, labels, ownLabels), row.Count, baseCount, numberIds,
                        sums.GetValueOrDefault(OptionKey(row), Empty), baseSums))],
                    hasOthers
                        ? Row(string.Empty, others.GetValueOrDefault(question.FieldId), baseCount, numberIds,
                            sums.GetValueOrDefault(new FormDashboardRowKey(FieldId: question.FieldId, Others: true), Empty), baseSums)
                        : null);
            })],
            peopleRows,
            peopleOthers);
    }

    /// <summary>
    /// Los ajustes guardados sin lo que ya no existe en la versión activa (E15, §Datos): una tarjeta que se fue no se oculta, y una
    /// tarjeta que ya no está, o que suma una pregunta de número que ya no está, cuenta la cantidad. No se reescriben: el próximo
    /// <c>PUT</c> los reemplaza.
    /// </summary>
    internal static FormDashboardSettingsResponse Settings(FormRecordSchema schema, FormDashboardSettingsData stored)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(stored);
        var numbers = NumberQuestions(schema)
            .Select(question => question.FieldId.ToString("D", CultureInfo.InvariantCulture)).ToHashSet(StringComparer.Ordinal);
        var countable = ChoiceQuestions(schema)
            .Select(question => ChoiceCardPrefix + question.FieldId.ToString("D", CultureInfo.InvariantCulture))
            .Append(RespondentsCard).ToHashSet(StringComparer.Ordinal);
        var cards = numbers.Select(fieldId => NumberCardPrefix + fieldId).Concat(countable).Append(ReceivedCard)
            .ToHashSet(StringComparer.Ordinal);
        return new FormDashboardSettingsResponse(
            [.. stored.HiddenCards.Where(cards.Contains)],
            stored.CountBy.Where(entry => countable.Contains(entry.Key) && (entry.Value == FormDashboardSettings.CountMetric
                    || (entry.Value.StartsWith(FormDashboardSettings.SumMetricPrefix, StringComparison.Ordinal)
                        && numbers.Contains(entry.Value[FormDashboardSettings.SumMetricPrefix.Length..]))))
                .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal));
    }

    /// <summary>
    /// Los inicios de los períodos entre dos días civiles, con los dos incluidos y también los vacíos: los últimos 366 si son más. Un
    /// primer día posterior al último deja solo el último.
    /// </summary>
    internal static IReadOnlyList<DateOnly> Periods(DateOnly firstDay, DateOnly lastDay, FormDashboardPeriod period)
    {
        var last = PeriodStart(lastDay, period);
        var first = Max(PeriodStart(Min(firstDay, lastDay), period), Shift(last, period, 1 - FormLimits.MaxDashboardBuckets));
        var starts = new List<DateOnly>();
        for (var start = first; ; start = Shift(start, period, 1))
        {
            starts.Add(start);
            if (start >= last) return starts;
        }
    }

    /// <summary>El inicio del período de un día: el mismo día, el lunes de su semana o el primero de su mes.</summary>
    internal static DateOnly PeriodStart(DateOnly day, FormDashboardPeriod period) => period switch
    {
        FormDashboardPeriod.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        FormDashboardPeriod.Month => new DateOnly(day.Year, day.Month, 1),
        _ => day,
    };

    /// <summary>
    /// Hasta seis filas tal cual o, si hay más, las cinco primeras y «Otras» (las demás): las filas ya vienen en el orden del reparto.
    /// </summary>
    internal static (IReadOnlyList<T> Rows, bool HasOthers) Shown<T>(IReadOnlyList<T> ordered)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        return ordered.Count <= FormLimits.MaxDashboardBreakdownRows
            ? (ordered, false)
            : ([.. ordered.Take(FormLimits.MaxDashboardBreakdownRows - 1)], true);
    }

    /// <summary>
    /// Una fila de un reparto: su cantidad y cada suma, con la parte de cada una sobre su base; las sumas de todas las preguntas de
    /// número de la versión activa, en cero si no hay. Una fila de persona lleva si cargó una cuenta o un cliente.
    /// </summary>
    internal static FormDashboardBreakdownRowResponse Row(string label, int count, int baseCount, IReadOnlyList<Guid> numberIds,
        IReadOnlyDictionary<Guid, decimal> sums, IReadOnlyDictionary<Guid, decimal> baseSums, FormRespondentKind? kind = null) =>
        new(label, count, Share(count, baseCount),
            numberIds.ToDictionary(id => id, id => FormCatalogValueText.Number(sums.GetValueOrDefault(id))),
            numberIds.ToDictionary(id => id, id => Share(sums.GetValueOrDefault(id), baseSums.GetValueOrDefault(id))), kind);

    /// <summary>La parte sobre su base, como fracción con dos decimales <c>AwayFromZero</c>; <c>null</c> sin base.</summary>
    internal static decimal? Share(decimal part, decimal whole) =>
        whole == 0 ? null : Math.Round(part / whole, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// La tarjeta de una pregunta de número: la suma tal cual (cero sin respuestas), el promedio a los decimales de la pregunta y el
    /// mínimo y el máximo (sin respuestas, <c>null</c>), y su total en cada período.
    /// </summary>
    internal static FormDashboardNumberCardResponse NumberCard(FormRecordSchemaQuestion question, FormDashboardNumberRow? stats,
        IReadOnlyList<(DateOnly Start, decimal Total)> buckets)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(buckets);
        var decimals = question.Decimals ?? 0;
        return new FormDashboardNumberCardResponse(
            question.FieldId,
            question.Label,
            decimals,
            FormCatalogValueText.Number(stats?.Sum ?? 0m),
            stats is { Count: > 0 }
                ? FormCatalogValueText.Number(Math.Round(stats.Sum / stats.Count, decimals, MidpointRounding.AwayFromZero))
                : null,
            stats is null ? null : FormCatalogValueText.Number(stats.Min),
            stats is null ? null : FormCatalogValueText.Number(stats.Max),
            [.. buckets.Select(bucket => new FormDashboardTotalBucketResponse(bucket.Start, FormCatalogValueText.Number(bucket.Total)))]);
    }

    // Las tarjetas de la versión activa: las preguntas de número y las de elegir (o sí o no).
    private static FormRecordSchemaQuestion[] NumberQuestions(FormRecordSchema schema) =>
        [.. schema.Questions.Where(question => !question.Retired && question.Type == FormQuestionType.Number)];

    private static FormRecordSchemaQuestion[] ChoiceQuestions(FormRecordSchema schema) =>
        [.. schema.Questions.Where(question => !question.Retired
            && question.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice or FormQuestionType.YesNo)];

    private static Dictionary<FormDashboardRowKey, IReadOnlyDictionary<Guid, decimal>> SumsByKey(IEnumerable<FormDashboardSumRow> rows) =>
        rows.GroupBy(row => row.Key).ToDictionary(group => group.Key,
            group => (IReadOnlyDictionary<Guid, decimal>)group.ToDictionary(row => row.NumberFieldId, row => row.Sum));

    private static FormDashboardRowKey OptionKey(FormDashboardOptionRow option) =>
        new(FieldId: option.FieldId, ChoiceId: option.ChoiceId, Bool: option.Bool);

    // Sí o no, como «true» o «false»; una opción propia, con la etiqueta de la versión más nueva que la tiene, y una de catálogo, con
    // la última etiqueta sellada.
    private static string OptionLabel(FormRecordSchemaQuestion question, FormDashboardOptionRow option,
        Dictionary<(Guid, Guid), string?> sealedLabels, Dictionary<(Guid, Guid), string> ownLabels)
    {
        if (option.Bool is { } value) return value ? YesValue : NoValue;
        if (option.ChoiceId is not { } choiceId) return string.Empty;
        var key = (question.FieldId, choiceId);
        return (question.CatalogId is null ? ownLabels.GetValueOrDefault(key) : null)
            ?? sealedLabels.GetValueOrDefault(key) ?? string.Empty;
    }

    private static Dictionary<(Guid, Guid), string> OwnLabels(FormRecordSchema schema)
    {
        var labels = new Dictionary<(Guid, Guid), string>();
        foreach (var question in schema.Versions.OrderByDescending(version => version.Number)
            .SelectMany(version => version.Questions).Where(question => question.CatalogId is null))
        {
            foreach (var option in question.Options) labels.TryAdd((question.FieldId, option.ChoiceId), option.Label);
        }

        return labels;
    }

    private DateOnly LocalDay(DateTime instantUtc, string timeZoneId) =>
        DateOnly.FromDateTime(zones.ConvertToLocal(instantUtc, timeZoneId));

    // Corre un inicio de período tantos períodos, sin salirse de las fechas que existen.
    private static DateOnly Shift(DateOnly start, FormDashboardPeriod period, int periods)
    {
        if (period == FormDashboardPeriod.Month)
        {
            var month = Math.Clamp(start.Year * 12L + start.Month - 1 + periods, 12L, DateOnly.MaxValue.Year * 12L + 11);
            return new DateOnly((int)(month / 12), (int)(month % 12) + 1, 1);
        }

        var days = period == FormDashboardPeriod.Week ? 7L * periods : periods;
        return DateOnly.FromDayNumber((int)Math.Clamp(start.DayNumber + days, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));
    }

    private static DateOnly Max(DateOnly left, DateOnly right) => left > right ? left : right;

    private static DateOnly Min(DateOnly left, DateOnly right) => left < right ? left : right;
}
