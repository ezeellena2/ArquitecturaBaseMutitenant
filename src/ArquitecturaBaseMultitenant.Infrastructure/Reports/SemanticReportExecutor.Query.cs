using System.Linq.Expressions;
using System.Reflection;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Reports;

/// <summary>
/// El armado de la consulta: cada valor de un filtro va como parámetro (una caja que EF evalúa antes de traducir), la agrupación
/// usa <see cref="ReportKey{T1}"/> y la proyección <see cref="ReportRow{T1, T2, T3}"/>, y todo se cuenta, ordena y corta en SQL.
/// </summary>
internal sealed partial class SemanticReportExecutor
{
    private static readonly MethodInfo GroupedMethod = typeof(SemanticReportExecutor).GetMethod(nameof(GroupedAsync),
        BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo TotalMethod = typeof(SemanticReportExecutor).GetMethod(nameof(TotalAsync),
        BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly MethodInfo CountDistinctMethod = typeof(SemanticReportExecutor).GetMethod(nameof(CountDistinctAsync),
        BindingFlags.NonPublic | BindingFlags.Static)!;
    private static readonly Type[] KeyTypes = [typeof(ReportKey<>), typeof(ReportKey<,>), typeof(ReportKey<,,>)];
    private static readonly ConstantExpression NoKey = Expression.Constant(null, typeof(object));
    private static readonly ConstantExpression NoMetric = Expression.Constant(null, typeof(decimal?));
    private const int MetricSlots = 5;
    private const int KeySlots = 3;

    internal static async Task<Result<ReportResult>> RunAsync<TRow>(
        ReportQuerySource<TRow> source, ReportPlan plan, Action<IQueryable<TRow>> onRowsFiltered, CancellationToken ct)
    {
        var filtered = source.Rows;
        var fields = source.Fields;
        if (plan.PermittedCompanyIds is { } permitted && plan.Dataset.CompanyDimension is { } companyDimension
            && source.AppliedDimensions?.Contains(companyDimension) != true)
        {
            filtered = RestrictCompany(filtered, Field(fields, companyDimension), permitted);
        }

        for (var index = 0; index < plan.Query.Filters.Count; index++)
        {
            var filter = plan.Query.Filters[index];
            if (source.AppliedDimensions?.Contains(filter.Dimension) == true) continue;
            var applied = Filter(filtered, Field(fields, filter.Dimension), Dimension(plan, filter.Dimension).Type, filter, plan);
            if (applied is null) return InvalidValue($"filters.{index}");
            filtered = applied;
        }

        if (plan.Named) onRowsFiltered(filtered);

        var columns = Columns(plan, plan.Named ? source.ColumnLabels : null);
        IReadOnlyList<object?[]> rows;
        int total;
        if (plan.Query.GroupBy.Count == 0)
        {
            rows = [await TotalsAsync(filtered, fields, plan, ct)];
            total = 1;
        }
        else
        {
            var expanded = source.ExpandGroups?.Invoke(filtered) ?? filtered;
            (rows, total) = await GroupAsync(expanded, fields, plan, ct);
        }

        var presentation = plan.Query.GroupBy.Select(_ => default(MetricPresentation))
            .Concat(plan.Query.Metrics.Select(selection => PresentMetric(plan, Metric(plan, selection.Key)))).ToArray();
        var shown = rows.Select(row => (IReadOnlyList<object?>)[.. row.Select((value, index) =>
            Shown(row, value, presentation[index], plan.CurrencyMinorUnits))]).ToArray();
        return new ReportResult(columns, shown, total, total > shown.Length, Subjects(plan, shown));
    }

    private static LambdaExpression Field(IReadOnlyDictionary<string, LambdaExpression> fields, string key) =>
        fields.TryGetValue(key, out var field) ? field
            : throw new InvalidOperationException($"The base query does not declare the field {key}.");

    private static ReportDimension Dimension(ReportPlan plan, string key) =>
        plan.Dataset.Dimensions.Single(dimension => dimension.Key == key);

    private static ValidationError InvalidValue(string path) => new(ReportQueryErrors.InvalidValueCode,
        "The report query is not valid for its dataset.",
        new Dictionary<string, string[]>(StringComparer.Ordinal) { [path] = [ReportQueryErrors.InvalidValueCode] });

    private static ReportColumn[] Columns(ReportPlan plan, IReadOnlyDictionary<string, string>? labels) =>
    [
        .. plan.Query.GroupBy.Select(group => new ReportColumn(group.Dimension,
            ColumnType(Dimension(plan, group.Dimension).Type), Label(plan, group.Dimension), labels?.GetValueOrDefault(group.Dimension))),
        .. plan.Query.Metrics.Select(metric => new ReportColumn(metric.Key, ReportColumnType.Number, Label(plan, metric.Key),
            labels?.GetValueOrDefault(metric.Key)) { IsMonetary = Metric(plan, metric.Key).Money is not null }),
    ];

    private static ReportColumnType ColumnType(ReportDimensionType type) => type switch
    {
        ReportDimensionType.CivilDate => ReportColumnType.Date,
        _ => Enum.Parse<ReportColumnType>(type.ToString()),
    };

    private static string Label(ReportPlan plan, string key) => $"Report.{plan.Dataset.Id}.Column.{key}";

    // El validador exige una moneda por fila. Sale de la clave de agrupación o de un filtro de valor único.
    private static MetricPresentation PresentMetric(ReportPlan plan, ReportMetric metric)
    {
        if (metric.Money is not { } currency) return new MetricPresentation(metric.Kind == ReportMetricKind.Avg ? 2 : null);
        for (var index = 0; index < plan.Query.GroupBy.Count; index++)
        {
            if (plan.Query.GroupBy[index].Dimension == currency) return new MetricPresentation(CurrencyIndex: index);
        }

        var filter = plan.Query.Filters.FirstOrDefault(filter => filter.Dimension == currency
            && (filter.Op == ReportFilterOperator.Eq || filter is { Op: ReportFilterOperator.In, Values.Count: 1 }));
        return new MetricPresentation(Currency: filter?.Op == ReportFilterOperator.In ? filter.Values![0] : filter?.Value);
    }

    private static object? Shown(object?[] row, object? value, MetricPresentation presentation,
        IReadOnlyDictionary<string, int>? currencyMinorUnits)
    {
        if (value is Enum item) return item.ToString();
        if (value is not decimal number) return value;

        var currency = presentation.CurrencyIndex is { } index ? row[index] as string : presentation.Currency;
        if (currency is not null && currencyMinorUnits?.TryGetValue(currency, out var scale) == true)
            return new Money(number, CurrencyCode.Create(currency).Value).Round(scale).Amount;
        return presentation.Digits is { } precision ? decimal.Round(number, precision, MidpointRounding.AwayFromZero) : number;
    }

    private readonly record struct MetricPresentation(int? Digits = null, int? CurrencyIndex = null, string? Currency = null);

    private static Guid[] Subjects(ReportPlan plan, IReadOnlyList<IReadOnlyList<object?>> rows)
    {
        var index = plan.Query.GroupBy.Select(group => group.Dimension).ToList().IndexOf(plan.Dataset.SubjectDimension ?? string.Empty);
        return index < 0 ? [] : [.. rows.Select(row => row[index]).OfType<Guid>().Distinct()];
    }

    // ---- Filtros ----

    private static IQueryable<TRow> RestrictCompany<TRow>(IQueryable<TRow> query, LambdaExpression field, IReadOnlySet<Guid> permitted)
    {
        if (permitted.Count == 0) return query.Where(_ => false);
        var ids = permitted.ToArray();
        var row = field.Parameters[0];
        var underlying = Nullable.GetUnderlyingType(field.Body.Type);
        if (underlying is not null)
        {
            var hasValue = Expression.NotEqual(field.Body, Expression.Constant(null, field.Body.Type));
            var value = Expression.Property(field.Body, nameof(Nullable<Guid>.Value));
            var contains = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)],
                Parameter(ids, typeof(Guid[])), value);
            return query.Where(Expression.Lambda<Func<TRow, bool>>(Expression.AndAlso(hasValue, contains), row));
        }
        var inPermitted = Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(Guid)],
            Parameter(ids, typeof(Guid[])), field.Body);
        return query.Where(Expression.Lambda<Func<TRow, bool>>(inPermitted, row));
    }

    internal static IQueryable<TRow>? Filter<TRow>(IQueryable<TRow> query, LambdaExpression field, ReportDimensionType type,
        ReportFilter filter, ReportPlan plan)
    {
        var row = field.Parameters[0];
        if (filter.Op == ReportFilterOperator.Contains)
            return query.ApplySearch(filter.Value, Expression.Lambda<Func<TRow, string?>>(field.Body, row));
        var predicate = type == ReportDimensionType.Date ? DatePredicate(field.Body, filter, plan) : ValuePredicate(field.Body, type, filter);
        return predicate is null ? null : query.Where(Expression.Lambda<Func<TRow, bool>>(predicate, row));
    }

    private static Expression? ValuePredicate(Expression field, ReportDimensionType type, ReportFilter filter)
    {
        var raw = filter.Op switch
        {
            ReportFilterOperator.In => filter.Values!,
            ReportFilterOperator.Between => [filter.From!, filter.To!],
            _ => [filter.Value!],
        };
        var values = raw.Select(value => Typed(field.Type, ReportFilterValue.Read(type, value)!)).ToArray();
        if (values.Any(value => value is null)) return null;
        if (filter.Op == ReportFilterOperator.In)
        {
            var array = Array.CreateInstance(field.Type, values.Length);
            for (var index = 0; index < values.Length; index++) array.SetValue(values[index], index);
            return Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [field.Type], Parameter(array, array.GetType()), field);
        }

        var value = Parameter(values[0], field.Type);
        return Compare(field, value, filter.Op, filter.Op == ReportFilterOperator.Between ? Parameter(values[1], field.Type) : null);
    }

    private static BinaryExpression Compare(Expression field, Expression value, ReportFilterOperator op, Expression? ceiling) => op switch
    {
        ReportFilterOperator.Neq => Expression.NotEqual(field, value),
        ReportFilterOperator.Gt => Expression.GreaterThan(field, value),
        ReportFilterOperator.Gte => Expression.GreaterThanOrEqual(field, value),
        ReportFilterOperator.Lt => Expression.LessThan(field, value),
        ReportFilterOperator.Lte => Expression.LessThanOrEqual(field, value),
        ReportFilterOperator.Between => Expression.AndAlso(Expression.GreaterThanOrEqual(field, value), Expression.LessThanOrEqual(field, ceiling!)),
        _ => Expression.Equal(field, value),
    };

    // El valor leído llevado al tipo del campo: un enum de C# por su nombre, sin distinguir mayúsculas; null si no existe.
    private static object? Typed(Type fieldType, object value)
    {
        var type = Nullable.GetUnderlyingType(fieldType) ?? fieldType;
        if (type.IsEnum) return Enum.TryParse(type, (string)value, ignoreCase: true, out var item) && Enum.IsDefined(type, item!) ? item : null;
        return type.IsInstanceOfType(value) ? value
            : throw new InvalidOperationException($"The field type {fieldType.Name} does not match its dimension.");
    }

    // Un día civil en la zona de la organización es [inicio, fin) en UTC: igual, distinto, antes, después, entre o en la lista.
    private static Expression DatePredicate(Expression field, ReportFilter filter, ReportPlan plan)
    {
        (DateTime StartUtc, DateTime EndUtc) Day(string? raw) => plan.DayRangeUtc((DateOnly)ReportFilterValue.Read(ReportDimensionType.Date, raw)!);
        Expression AtLeast(DateTime instant) => Expression.GreaterThanOrEqual(field, Parameter(instant, field.Type));
        Expression Before(DateTime instant) => Expression.LessThan(field, Parameter(instant, field.Type));
        Expression Within((DateTime StartUtc, DateTime EndUtc) day) => Expression.AndAlso(AtLeast(day.StartUtc), Before(day.EndUtc));
        return filter.Op switch
        {
            ReportFilterOperator.Eq => Within(Day(filter.Value)),
            ReportFilterOperator.Neq => Expression.OrElse(Before(Day(filter.Value).StartUtc), AtLeast(Day(filter.Value).EndUtc)),
            ReportFilterOperator.Gt => AtLeast(Day(filter.Value).EndUtc),
            ReportFilterOperator.Gte => AtLeast(Day(filter.Value).StartUtc),
            ReportFilterOperator.Lt => Before(Day(filter.Value).StartUtc),
            ReportFilterOperator.Lte => Before(Day(filter.Value).EndUtc),
            ReportFilterOperator.Between => Expression.AndAlso(AtLeast(Day(filter.From).StartUtc), Before(Day(filter.To).EndUtc)),
            ReportFilterOperator.In => filter.Values!.Select(value => Within(Day(value))).Aggregate(Expression.OrElse),
            _ => throw new InvalidOperationException($"The operator {filter.Op} does not apply to a date."),
        };
    }

    // Un valor que EF lee como parámetro y no como literal: la caja se evalúa antes de traducir.
    private static UnaryExpression Parameter(object? value, Type type) =>
        Expression.Convert(Expression.Property(Expression.Constant(new ReportValueBox(value)), nameof(ReportValueBox.Value)), type);

    private sealed record ReportValueBox(object? Value);

    // ---- Agrupación ----

    private static Task<(IReadOnlyList<object?[]> Rows, int Total)> GroupAsync<TRow>(IQueryable<TRow> query,
        IReadOnlyDictionary<string, LambdaExpression> fields, ReportPlan plan, CancellationToken ct)
    {
        var row = Expression.Parameter(typeof(TRow), "row");
        var keys = plan.Query.GroupBy.Select(group => Key(Bind(Field(fields, group.Dimension), row), group.Bucket, plan)).ToArray();
        var keyType = KeyTypes[keys.Length - 1].MakeGenericType([.. keys.Select(key => key.Type)]);
        var keyLambda = Expression.Lambda(New(keyType, keys), row);

        var grouping = Expression.Parameter(typeof(IGrouping<,>).MakeGenericType(keyType, typeof(TRow)), "group");
        var groupKey = Expression.Property(grouping, nameof(IGrouping<object, object>.Key));
        var metrics = plan.Query.Metrics.Select(selection => Metric(grouping, Metric(plan, selection.Key), fields)).ToList();
        while (metrics.Count < MetricSlots) metrics.Add(NoMetric);
        var rowKeys = keys.Select((_, index) => (Expression)Expression.Property(groupKey, $"K{index + 1}")).ToList();
        while (rowKeys.Count < KeySlots) rowKeys.Add(NoKey);
        var rowType = typeof(ReportRow<,,>).MakeGenericType([.. rowKeys.Select(key => key.Type)]);
        var projected = New(rowType, [.. rowKeys, .. metrics]);
        var select = Expression.Lambda(projected, grouping);

        var method = GroupedMethod.MakeGenericMethod(typeof(TRow), keyType, rowType);
        return (Task<(IReadOnlyList<object?[]>, int)>)method.Invoke(null, [query, keyLambda, select, Order(plan), plan, ct])!;
    }

    private static async Task<(IReadOnlyList<object?[]> Rows, int Total)> GroupedAsync<TRow, TKey, TOut>(IQueryable<TRow> query,
        Expression<Func<TRow, TKey>> key, Expression<Func<IGrouping<TKey, TRow>, TOut>> select,
        IReadOnlyList<(string Member, bool Desc)> order, ReportPlan plan, CancellationToken ct) where TOut : IReportGroupRow
    {
        var grouped = query.GroupBy(key).Select(select);
        var total = await grouped.CountAsync(ct);
        // Una descarga es todo o nada: si pasa el tope, no se leen filas que se van a tirar.
        if (plan.WholeOnly && total > plan.MaxRows) return ([], total);
        var ordered = order.Aggregate(grouped, (current, step) => OrderBy(current, step.Member, step.Desc, current != grouped));
        var rows = await ordered.Take(plan.MaxRows).ToListAsync(ct);
        return ([.. rows.Select(item => item.Values(plan.Query.GroupBy.Count, plan.Query.Metrics.Count))], total);
    }

    // Lo pedido primero y después cada clave, para que el corte sea estable.
    private static List<(string Member, bool Desc)> Order(ReportPlan plan)
    {
        string Member(string key)
        {
            var group = plan.Query.GroupBy.Select(item => item.Dimension).ToList().IndexOf(key);
            return group >= 0 ? $"K{group + 1}" : $"M{plan.Query.Metrics.Select(item => item.Key).ToList().IndexOf(key) + 1}";
        }

        var steps = plan.Query.Sort.Select(sort => (Member(sort.Key), sort.Desc)).ToList();
        steps.AddRange(plan.Query.GroupBy.Select((_, index) => ($"K{index + 1}", false))
            .Where(step => steps.All(existing => existing.Item1 != step.Item1)));
        return steps;
    }

    private static IQueryable<TOut> OrderBy<TOut>(IQueryable<TOut> query, string member, bool desc, bool then)
    {
        var row = Expression.Parameter(typeof(TOut), "row");
        var property = Expression.Property(row, member);
        var name = (then ? "Then" : "Order") + (desc ? "ByDescending" : "By");
        var call = Expression.Call(typeof(Queryable), name, [typeof(TOut), property.Type], query.Expression,
            Expression.Quote(Expression.Lambda(property, row)));
        return query.Provider.CreateQuery<TOut>(call);
    }

    // Una fecha agrupada: el día civil en la zona de la organización, el lunes de su semana o el primero de su mes.
    private static Expression Key(Expression field, ReportDateBucket? bucket, ReportPlan plan)
    {
        if (bucket is not { } period) return field;
        var underlying = Nullable.GetUnderlyingType(field.Type);
        var value = underlying is null ? field : Expression.Property(field, nameof(Nullable<DateOnly>.Value));
        var day = value.Type == typeof(DateOnly) ? value : LocalDay(value, plan);
        day = BucketDay(day, period);
        return underlying is not null
            ? Expression.Condition(Expression.Equal(field, Expression.Constant(null, field.Type)), Expression.Constant(null, typeof(DateOnly?)),
                Expression.Convert(day, typeof(DateOnly?)))
            : day;
    }

    private static MethodCallExpression LocalDay(Expression instant, ReportPlan plan)
    {
        var local = Expression.Call(typeof(TimeZoneInfo), nameof(TimeZoneInfo.ConvertTimeBySystemTimeZoneId), null, instant,
            Parameter(plan.TimeZoneId, typeof(string)));
        return Expression.Call(typeof(DateOnly), nameof(DateOnly.FromDateTime), null, local);
    }

    private static Expression BucketDay(Expression day, ReportDateBucket period) => period switch
    {
        ReportDateBucket.Week => AddDays(day, Expression.Negate(Expression.Modulo(Expression.Add(
            Expression.Convert(Expression.Property(day, nameof(DateOnly.DayOfWeek)), typeof(int)), Expression.Constant(6)),
            Expression.Constant(7)))),
        ReportDateBucket.Month => AddDays(day, Expression.Subtract(Expression.Constant(1), Expression.Property(day, nameof(DateOnly.Day)))),
        _ => day,
    };

    private static MethodCallExpression AddDays(Expression day, Expression days) =>
        Expression.Call(day, nameof(DateOnly.AddDays), null, days);

    private static NewExpression New(Type type, IReadOnlyList<Expression> arguments)
    {
        var constructor = type.GetConstructors().Single();
        var members = constructor.GetParameters()
            .Select(parameter => (MemberInfo)type.GetProperty(char.ToUpperInvariant(parameter.Name![0]) + parameter.Name[1..])!).ToArray();
        return Expression.New(constructor, arguments, members);
    }

    private static Expression Bind(LambdaExpression field, ParameterExpression row) =>
        new ParameterSwap(field.Parameters[0], row).Visit(field.Body)!;

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    // ---- Métricas ----

    private static ReportMetric Metric(ReportPlan plan, string key) => plan.Dataset.Metrics.Single(metric => metric.Key == key);

    private static Expression Metric(ParameterExpression grouping, ReportMetric metric, IReadOnlyDictionary<string, LambdaExpression> fields)
    {
        var rowType = grouping.Type.GetGenericArguments()[1];
        if (metric.Kind == ReportMetricKind.Count)
            return Expression.Convert(Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [rowType], grouping), typeof(decimal?));
        var of = Field(fields, metric.Of ?? throw new InvalidOperationException($"The metric {metric.Key} measures nothing."));
        if (metric.Kind == ReportMetricKind.CountDistinct)
        {
            var values = Expression.Call(typeof(Enumerable), nameof(Enumerable.Select), [rowType, of.ReturnType], grouping, of);
            var distinct = Expression.Call(typeof(Enumerable), nameof(Enumerable.Distinct), [of.ReturnType], values);
            return Expression.Convert(Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [of.ReturnType], distinct), typeof(decimal?));
        }

        return Expression.Call(typeof(Enumerable), Aggregate(metric.Kind), [rowType], grouping, Number(of));
    }

    private static string Aggregate(ReportMetricKind kind) => kind switch
    {
        ReportMetricKind.Sum => nameof(Enumerable.Sum),
        ReportMetricKind.Avg => nameof(Enumerable.Average),
        ReportMetricKind.Min => nameof(Enumerable.Min),
        ReportMetricKind.Max => nameof(Enumerable.Max),
        _ => throw new InvalidOperationException($"The metric kind {kind} is not an aggregate."),
    };

    private static LambdaExpression Number(LambdaExpression of) =>
        Expression.Lambda(Expression.Convert(of.Body, typeof(decimal?)), of.Parameters);

    // ---- Sin agrupar: una sola fila con cada métrica sobre todo lo filtrado ----

    private static async Task<object?[]> TotalsAsync<TRow>(IQueryable<TRow> query, IReadOnlyDictionary<string, LambdaExpression> fields,
        ReportPlan plan, CancellationToken ct)
    {
        var values = new List<object?>();
        foreach (var selection in plan.Query.Metrics)
        {
            var metric = Metric(plan, selection.Key);
            values.Add(metric.Kind switch
            {
                ReportMetricKind.Count => (decimal)await query.CountAsync(ct),
                ReportMetricKind.CountDistinct => await (Task<decimal?>)CountDistinctMethod
                    .MakeGenericMethod(typeof(TRow), Field(fields, metric.Of!).ReturnType)
                    .Invoke(null, [query, Field(fields, metric.Of!), ct])!,
                _ => await (Task<decimal?>)TotalMethod.MakeGenericMethod(typeof(TRow))
                    .Invoke(null, [query, (Expression<Func<TRow, decimal?>>)Number(Field(fields, metric.Of!)), metric.Kind, ct])!,
            });
        }

        return [.. values];
    }

    private static async Task<decimal?> CountDistinctAsync<TRow, TValue>(IQueryable<TRow> query, Expression<Func<TRow, TValue>> of,
        CancellationToken ct)
    {
        var values = query.Select(of);
        var type = typeof(TValue);
        // COUNT(DISTINCT) excluye null al agrupar. El SELECT DISTINCT del total tiene que hacer lo mismo.
        if (!type.IsValueType || Nullable.GetUnderlyingType(type) is not null)
        {
            var value = Expression.Parameter(type, "value");
            var present = Expression.Lambda<Func<TValue, bool>>(Expression.NotEqual(value, Expression.Constant(null, type)), value);
            values = values.Where(present);
        }
        return await values.Distinct().CountAsync(ct);
    }

    private static Task<decimal?> TotalAsync<TRow>(IQueryable<TRow> query, Expression<Func<TRow, decimal?>> of, ReportMetricKind kind,
        CancellationToken ct) => kind switch
        {
            ReportMetricKind.Sum => query.SumAsync(of, ct),
            ReportMetricKind.Avg => query.AverageAsync(of, ct),
            ReportMetricKind.Min => query.MinAsync(of, ct),
            _ => query.MaxAsync(of, ct),
        };
}
