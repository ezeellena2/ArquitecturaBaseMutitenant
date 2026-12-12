using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

/// <summary>
/// El tablero de respuestas (E15, B9 y precisión 9), con <see cref="FormRecordQueryFilters"/>, la misma función de filtros que la
/// planilla: todo se agrupa en SQL y nada trae las respuestas a memoria. Los períodos se agrupan en la zona de quien mira, con
/// <see cref="TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime, string)"/> (<c>AT TIME ZONE</c>) dentro del <c>GroupBy</c>, como
/// <c>AssistantUsageReader</c>, y las semanas empiezan el lunes. En «elegir varias» una respuesta cuenta en cada opción que eligió, y
/// en lo que contestó la pregunta y en «Otras», una vez.
/// </summary>
internal sealed partial class FormRecordReader
{
    private static readonly FormDashboardSourceResponse EmptyDashboard = new(new FormDashboardCounts(0, null, null), [], [], [], [], [], []);

    public async Task<FormDashboardSourceResponse> ListDashboardAsync(FormRecordQuery query, FormDashboardQuery dashboard,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(dashboard);
        if (query.VersionIds.Count == 0) return EmptyDashboard;

        var tenantId = tenantContext.RequiredTenantId;
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query);
        var counts = await Form(tenantId, query)
            .Select(_ => new FormDashboardCounts(matching.Count(), matching.Min(record => (DateTime?)record.SubmittedAtUtc),
                matching.Max(record => (DateTime?)record.SubmittedAtUtc)))
            .FirstOrDefaultAsync(ct);
        if (counts is not { Total: > 0 }) return EmptyDashboard;

        Guid[] numberIds = [.. dashboard.NumberFieldIds];
        Guid[] choiceIds = [.. dashboard.ChoiceFieldIds];
        var numberValues = NumberValues(tenantId, numberIds);
        var answers = from value in FormRecordQueryFilters.Values(context, tenantId).Where(value => choiceIds.Contains(value.FieldId))
                      join record in matching on value.RecordId equals record.Id
                      select new { value.FieldId, value.ChoiceId, value.BoolValue, value.RecordId, record.SubmittedAtUtc };
        var answered = answers.Select(answer => new { answer.FieldId, answer.RecordId }).Distinct();

        var answeredNumbers = from value in numberValues
                              join record in matching on value.RecordId equals record.Id
                              select value;
        var numbers = numberIds.Length == 0 ? [] : await answeredNumbers
            .GroupBy(value => value.FieldId)
            .Select(group => new FormDashboardNumberRow(group.Key, group.Count(), group.Sum(value => value.NumberValue!.Value),
                group.Min(value => value.NumberValue!.Value), group.Max(value => value.NumberValue!.Value)))
            .ToListAsync(ct);

        var bucketsFromUtc = dashboard.BucketsFromUtc;
        var periods = Periods(matching.Where(record => record.SubmittedAtUtc >= bucketsFromUtc), dashboard.TimeZoneId, dashboard.Period);
        var received = await periods.GroupBy(period => period.Start)
            .Select(group => new FormDashboardBucketRow(null, group.Key, group.Count(), 0m))
            .ToListAsync(ct);
        var totalled = from period in periods
                       join value in numberValues on period.RecordId equals value.RecordId
                       group value by new { value.FieldId, period.Start } into bucket
                       select new FormDashboardBucketRow(bucket.Key.FieldId, bucket.Key.Start, 0, bucket.Sum(value => value.NumberValue!.Value));
        var totals = numberIds.Length == 0 ? [] : await totalled.ToListAsync(ct);

        var options = choiceIds.Length == 0 ? [] : await answers
            .GroupBy(answer => new { answer.FieldId, answer.ChoiceId, answer.BoolValue })
            .Select(group => new FormDashboardOptionRow(group.Key.FieldId, group.Key.ChoiceId, group.Key.BoolValue,
                group.Select(answer => answer.RecordId).Distinct().Count(), group.Max(answer => answer.SubmittedAtUtc)))
            .ToListAsync(ct);
        var answeredCounts = choiceIds.Length == 0 ? [] : await answered.GroupBy(answer => answer.FieldId)
            .Select(group => new FormDashboardAnsweredRow(group.Key, group.Count()))
            .ToListAsync(ct);
        var answeredSummed = from answer in answered
                             join value in numberValues on answer.RecordId equals value.RecordId
                             group value by new { answer.FieldId, NumberFieldId = value.FieldId } into summed
                             select new { summed.Key.FieldId, summed.Key.NumberFieldId, Sum = summed.Sum(value => value.NumberValue!.Value) };
        var answeredSums = choiceIds.Length == 0 || numberIds.Length == 0 ? [] : await answeredSummed.ToListAsync(ct);

        // Las personas que más cargaron y, con la misma cantidad, la más reciente; las cuentas dadas de baja van juntas, sin id.
        var respondents = await matching
            .GroupBy(record => new { record.RespondentKind, record.RespondentUserId, record.RespondentContactId })
            .Select(group => new
            {
                group.Key.RespondentKind,
                group.Key.RespondentUserId,
                group.Key.RespondentContactId,
                Count = group.Count(),
                LastUtc = group.Max(record => record.SubmittedAtUtc),
            })
            .OrderByDescending(row => row.Count).ThenByDescending(row => row.LastUtc).ThenBy(row => row.RespondentKind)
            .ThenBy(row => row.RespondentUserId).ThenBy(row => row.RespondentContactId)
            .Take(FormLimits.MaxDashboardBreakdownRows + 1)
            .Select(row => new FormDashboardRespondentRow(row.RespondentKind, row.RespondentUserId, row.RespondentContactId, row.Count,
                row.LastUtc))
            .ToListAsync(ct);

        var states = await matching.GroupBy(record => record.State)
            .Select(group => new FormDashboardStateResponse(group.Key, group.Count())).ToArrayAsync(ct);
        return new FormDashboardSourceResponse(counts, numbers, [.. received, .. totals], options, answeredCounts,
            [.. answeredSums.Select(sum => new FormDashboardSumRow(new FormDashboardRowKey(FieldId: sum.FieldId), sum.NumberFieldId, sum.Sum))],
            respondents)
        {
            States = [.. states.OrderBy(state => state.State)],
        };
    }

    public async Task<FormDashboardBreakdownResponse> ListDashboardBreakdownAsync(FormRecordQuery query, FormDashboardShownQuery shown,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(shown);
        if (query.VersionIds.Count == 0) return new FormDashboardBreakdownResponse([], [], []);

        var tenantId = tenantContext.RequiredTenantId;
        var matching = FormRecordQueryFilters.Filter(context, tenantId, query);
        var values = FormRecordQueryFilters.Values(context, tenantId);
        Guid[] numberIds = [.. shown.NumberFieldIds];
        var numberValues = NumberValues(tenantId, numberIds);
        var sums = new List<FormDashboardSumRow>();

        // Las opciones que se muestran: un sí o no por su valor, y una opción por su id (en dos preguntas de un mismo catálogo, el
        // mismo id: se separan por pregunta).
        Guid[] optionFieldIds = [.. shown.Options.Select(key => key.FieldId).OfType<Guid>().Distinct()];
        Guid?[] optionChoiceIds = [.. shown.Options.Where(key => key.ChoiceId is not null).Select(key => key.ChoiceId).Distinct()];
        var chosen = values.Where(value => optionFieldIds.Contains(value.FieldId)
            && (value.BoolValue != null || optionChoiceIds.Contains(value.ChoiceId)));
        if (numberIds.Length > 0 && optionFieldIds.Length > 0)
        {
            var optionSummed = from choice in chosen
                               join record in matching on choice.RecordId equals record.Id
                               join value in numberValues on choice.RecordId equals value.RecordId
                               group value by new { choice.FieldId, choice.ChoiceId, choice.BoolValue, NumberFieldId = value.FieldId }
                                   into summed
                               select new
                               {
                                   summed.Key.FieldId,
                                   summed.Key.ChoiceId,
                                   summed.Key.BoolValue,
                                   summed.Key.NumberFieldId,
                                   Sum = summed.Sum(value => value.NumberValue!.Value),
                               };
            var optionSums = await optionSummed.ToListAsync(ct);
            sums.AddRange(Wanted(shown.Options, optionSums.Select(sum => new FormDashboardSumRow(
                new FormDashboardRowKey(FieldId: sum.FieldId, ChoiceId: sum.ChoiceId, Bool: sum.BoolValue), sum.NumberFieldId, sum.Sum))));
        }

        var others = new List<FormDashboardOthersRow>();
        if (OthersOf(tenantId, matching, shown) is { } otherKeys)
        {
            others = await otherKeys.GroupBy(key => key.FieldId)
                .Select(group => new FormDashboardOthersRow(group.Key, group.Count()))
                .ToListAsync(ct);
            if (numberIds.Length > 0)
            {
                var otherSummed = from key in otherKeys
                                  join value in numberValues on key.RecordId equals value.RecordId
                                  group value by new { key.FieldId, NumberFieldId = value.FieldId } into summed
                                  select new { summed.Key.FieldId, summed.Key.NumberFieldId, Sum = summed.Sum(value => value.NumberValue!.Value) };
                var otherSums = await otherSummed.ToListAsync(ct);
                sums.AddRange(otherSums.Select(sum => new FormDashboardSumRow(new FormDashboardRowKey(FieldId: sum.FieldId, Others: true),
                    sum.NumberFieldId, sum.Sum)));
            }
        }

        if (numberIds.Length > 0 && shown.Respondents.Count > 0)
            sums.AddRange(Wanted(shown.Respondents, await RespondentSumsAsync(matching, numberValues, shown.Respondents, ct)));

        // La última etiqueta sellada de cada opción que se muestra, entre todas las respuestas del formulario, como «Filtros».
        var labelled = from choice in chosen.Where(value => value.ChoiceId != null)
                       join record in FormRecordQueryFilters.Records(context, tenantId, query) on choice.RecordId equals record.Id
                       select new { choice.FieldId, ChoiceId = choice.ChoiceId!.Value, choice.ChoiceLabel, record.SubmittedAtUtc, RecordId = record.Id };
        var labels = optionChoiceIds.Length == 0 ? [] : await labelled.Select(label => new { label.FieldId, label.ChoiceId }).Distinct()
            .Select(key => new FormDashboardLabelRow(key.FieldId, key.ChoiceId, labelled
                .Where(label => label.FieldId == key.FieldId && label.ChoiceId == key.ChoiceId)
                .OrderByDescending(label => label.SubmittedAtUtc).ThenByDescending(label => label.RecordId)
                .Select(label => label.ChoiceLabel).FirstOrDefault()))
            .ToListAsync(ct);

        return new FormDashboardBreakdownResponse(sums, others, labels);
    }

    public Task<string?> FindDashboardSettingsAsync(Guid userId, Guid formId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormDashboardSettings>().AsNoTracking()
            .Where(settings => settings.TenantId == tenantId && settings.UserId == userId && settings.DefinitionId == formId)
            .Select(settings => (string?)settings.Settings)
            .FirstOrDefaultAsync(ct);
    }

    // Las respuestas que eligieron alguna opción que no se muestra de cada pregunta con «Otras», una vez por pregunta; null sin ninguna.
    private IQueryable<OtherKey>? OthersOf(Guid tenantId, IQueryable<FormRecord> matching, FormDashboardShownQuery shown)
    {
        IQueryable<OtherKey>? keys = null;
        foreach (var (fieldId, shownChoiceIds) in shown.OthersShownChoiceIds)
        {
            Guid?[] excluded = [.. shownChoiceIds.Select(id => (Guid?)id)];
            var field = from value in FormRecordQueryFilters.Values(context, tenantId)
                            .Where(value => value.FieldId == fieldId && value.ChoiceId != null && !excluded.Contains(value.ChoiceId))
                        join record in matching on value.RecordId equals record.Id
                        select new OtherKey { FieldId = value.FieldId, RecordId = value.RecordId };
            keys = keys is null ? field : keys.Concat(field);
        }

        return keys?.Distinct();
    }

    // Las sumas de las personas que se muestran: por su cuenta o su contacto, o todas las que ya no tienen id (una baja).
    private static async Task<IEnumerable<FormDashboardSumRow>> RespondentSumsAsync(IQueryable<FormRecord> matching,
        IQueryable<FormRecordValue> numberValues, IReadOnlyList<FormDashboardRowKey> people, CancellationToken ct)
    {
        Guid[] userIds = [.. people.Where(person => person.UserId is not null).Select(person => person.UserId!.Value)];
        Guid[] contactIds = [.. people.Where(person => person.ContactId is not null).Select(person => person.ContactId!.Value)];
        var withoutAccount = people.Any(person => person is { Kind: FormRespondentKind.Member, UserId: null });
        var withoutContact = people.Any(person => person is { Kind: FormRespondentKind.Contact, ContactId: null });
        // Cada tipo usa el índice de su identificador. Una lista vacía no necesita recorrer un índice.
        var empty = matching.Where(_ => false);
        var accounts = userIds.Length == 0 ? empty
            : matching.Where(record => record.RespondentUserId != null && userIds.Contains(record.RespondentUserId.Value));
        var contacts = contactIds.Length == 0 ? empty
            : matching.Where(record => record.RespondentContactId != null && contactIds.Contains(record.RespondentContactId.Value));
        var records = accounts.Concat(contacts);
        if (withoutAccount)
            records = records.Concat(matching.Where(record => record.RespondentKind == FormRespondentKind.Member && record.RespondentUserId == null));
        if (withoutContact)
            records = records.Concat(matching.Where(record => record.RespondentKind == FormRespondentKind.Contact && record.RespondentContactId == null));
        var personSummed = from record in records
                           join value in numberValues on record.Id equals value.RecordId
                           group value by new { record.RespondentKind, record.RespondentUserId, record.RespondentContactId, NumberFieldId = value.FieldId }
                               into person
                           select new
                           {
                               person.Key.RespondentKind,
                               person.Key.RespondentUserId,
                               person.Key.RespondentContactId,
                               person.Key.NumberFieldId,
                               Sum = person.Sum(value => value.NumberValue!.Value),
                           };
        var summed = await personSummed.ToListAsync(ct);
        return summed.Select(sum => new FormDashboardSumRow(new FormDashboardRowKey(Kind: sum.RespondentKind, UserId: sum.RespondentUserId,
            ContactId: sum.RespondentContactId), sum.NumberFieldId, sum.Sum));
    }

    // Solo las filas que se muestran: una consulta por lote puede traer de más (el mismo id de opción en otra pregunta, o una cuenta
    // que también fue un contacto).
    private static IEnumerable<FormDashboardSumRow> Wanted(IReadOnlyList<FormDashboardRowKey> keys, IEnumerable<FormDashboardSumRow> rows)
    {
        var wanted = keys.ToHashSet();
        return rows.Where(row => wanted.Contains(row.Key));
    }

    private IQueryable<FormRecordValue> NumberValues(Guid tenantId, Guid[] numberIds) =>
        FormRecordQueryFilters.Values(context, tenantId).Where(value => numberIds.Contains(value.FieldId) && value.NumberValue != null);

    // El inicio del período de cada respuesta en la zona de quien mira: el día civil, el lunes de su semana o el primero de su mes.
    private static IQueryable<PeriodKey> Periods(IQueryable<FormRecord> records, string timeZoneId, FormDashboardPeriod period)
    {
        var days = records.Select(record => new
        {
            record.Id,
            Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(record.SubmittedAtUtc, timeZoneId)),
        });
        return period switch
        {
            FormDashboardPeriod.Week => days.Select(day => new PeriodKey
            {
                RecordId = day.Id,
                Start = day.Day.AddDays(-(((int)day.Day.DayOfWeek + 6) % 7)),
            }),
            FormDashboardPeriod.Month => days.Select(day => new PeriodKey { RecordId = day.Id, Start = day.Day.AddDays(1 - day.Day.Day) }),
            _ => days.Select(day => new PeriodKey { RecordId = day.Id, Start = day.Day }),
        };
    }

    // EF compone sobre PeriodKey y OtherKey solo con los miembros asignados en la proyección: cada una los asigna todos.

    /// <summary>Una respuesta con el inicio de su período.</summary>
    private sealed class PeriodKey
    {
        public Guid RecordId { get; init; }
        public DateOnly Start { get; init; }
    }

    /// <summary>Una respuesta en «Otras» de una pregunta.</summary>
    private sealed class OtherKey
    {
        public Guid FieldId { get; init; }
        public Guid RecordId { get; init; }
    }
}
