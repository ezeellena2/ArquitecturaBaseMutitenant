using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;

/// <summary>Construye orden, búsqueda y paginación con expresiones EF traducibles a PostgreSQL. Solo acepta campos declarados por el reader y mantiene un desempate estable entre páginas.</summary>
public static class QueryableExtensions
{
    private static readonly MethodInfo LowerMethod = typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!;
    private static readonly MethodInfo UnaccentMethod = typeof(SearchFunctions).GetMethod(nameof(SearchFunctions.Unaccent))!;
    private static readonly MethodInfo LikeMethod = typeof(DbFunctionsExtensions).GetMethod(nameof(DbFunctionsExtensions.Like),
        [typeof(DbFunctions), typeof(string), typeof(string), typeof(string)])!;
    private static readonly MethodInfo RowLessThanMethod = typeof(NpgsqlDbFunctionsExtensions)
        .GetMethod(nameof(NpgsqlDbFunctionsExtensions.LessThan),
            [typeof(DbFunctions), typeof(ITuple), typeof(ITuple)])!;
    private static readonly MethodInfo StringCompareMethod = typeof(string).GetMethod(nameof(string.Compare),
        [typeof(string), typeof(string)])!;
    private static readonly ConcurrentDictionary<MemberKey, Delegate> MemberAccessors = new();

    /// <summary>
    /// Ordena por un campo de la lista blanca (sin distinguir mayúsculas) con la regla de todas las tablas (decisión 264):
    /// lo vacío va al final en los dos sentidos; un enum (un estado, un tipo) ordena por el orden en que se declaró, el de
    /// su circuito, también si se guarda como texto, y nunca por su texto; un campo con varias claves se declara con un
    /// tipo anónimo (<c>row =&gt; new { row.Prefix, row.Number }</c>) y queda vacío si le falta alguna. Con el mismo valor,
    /// las filas siguen el orden de siempre de la lista (<paramref name="defaultSort"/>) y al final
    /// <paramref name="tieBreaker"/>, que debe ser una clave única (normalmente el Id): sin desempate, dos páginas
    /// consecutivas (cada una un LIMIT/OFFSET independiente) pueden repetir o saltear filas. Sin orden pedido, usa
    /// <paramref name="defaultSort"/>. Un campo fuera de la lista es un error de programación: el validador de la consulta
    /// ya tuvo que rechazarlo.
    /// </summary>
    public static IQueryable<T> ApplySort<T>(
        this IQueryable<T> query,
        SortDescriptor? sort,
        IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortableFields,
        SortDescriptor defaultSort,
        Expression<Func<T, object?>> tieBreaker)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(sortableFields);
        ArgumentNullException.ThrowIfNull(defaultSort);
        ArgumentNullException.ThrowIfNull(tieBreaker);

        // PostgreSQL ya deja NULL al final en un ASC: ahí el «es nulo» solo hace falta en un DESC o en un campo con varias
        // claves, y repetiría la clave, que puede ser una subconsulta. En memoria (los tests) siempre va.
        var nullsLastWhenAscending = query.Provider is IAsyncQueryProvider;
        IOrderedQueryable<T>? ordered = null;
        foreach (var key in SortKeys(sort, sortableFields, defaultSort))
        {
            ordered = OrderBy(query, ordered, key, nullsLastWhenAscending);
        }

        return ordered!.ThenBy(tieBreaker);
    }

    /// <summary>
    /// «<c>a</c> va antes que <c>b</c>» en el orden de <see cref="ApplySort{T}"/> con los mismos argumentos (decisión 264), como una
    /// expresión que EF traduce: ubica una fila en su lista (la anterior, la siguiente y cuántas van antes) con subconsultas, sin
    /// funciones de ventana ni traer los ids. Compara clave por clave como el ORDER BY de PostgreSQL: lo vacío al final en los dos
    /// sentidos, un enum por el orden en que se declaró, NULL al final en un ASC y al principio en un DESC, y con todo igual, el orden
    /// de siempre y después <paramref name="tieBreaker"/>, ascendente.
    /// </summary>
    public static Expression<Func<T, T, bool>> SortPrecedes<T>(
        SortDescriptor? sort,
        IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortableFields,
        SortDescriptor defaultSort,
        Expression<Func<T, object?>> tieBreaker)
    {
        ArgumentNullException.ThrowIfNull(sortableFields);
        ArgumentNullException.ThrowIfNull(defaultSort);
        ArgumentNullException.ThrowIfNull(tieBreaker);

        var first = Expression.Parameter(typeof(T), "a");
        var second = Expression.Parameter(typeof(T), "b");
        var steps = new List<(LambdaExpression Value, bool Descending)>();
        foreach (var key in SortKeys(sort, sortableFields, defaultSort))
        {
            var parameter = key.Key.Parameters[0];
            var parts = Parts(key.Key.Body);
            if (Empty(parts) is { } empty) steps.Add((Expression.Lambda(empty, parameter), false));
            steps.AddRange(parts.Select(part => ((LambdaExpression)Expression.Lambda(Ordinal(part), parameter), key.Descending)));
        }

        steps.AddRange(Parts(tieBreaker.Body).Select(part => ((LambdaExpression)Expression.Lambda(part, tieBreaker.Parameters[0]), false)));

        // a antes que b: antes en el primer paso, o igual en él y antes en lo que sigue.
        Expression? precedes = null;
        for (var index = steps.Count - 1; index >= 0; index--)
        {
            var (value, descending) = steps[index];
            var left = Bind(value, first);
            var right = Bind(value, second);
            var before = Before(left, right, descending);
            precedes = precedes is null ? before : Expression.OrElse(before, Expression.AndAlso(Expression.Equal(left, right), precedes));
        }

        return Expression.Lambda<Func<T, T, bool>>(precedes!, first, second);
    }

    // Las claves del orden: la pedida y la de siempre; pedir el campo del orden de siempre no lo repite: manda el sentido pedido.
    private static SortKey<T>[] SortKeys<T>(SortDescriptor? sort,
        IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortableFields, SortDescriptor defaultSort)
    {
        var usual = new SortKey<T>(Field(sortableFields, defaultSort.Field), defaultSort.Descending);
        return sort is null || string.Equals(sort.Field, defaultSort.Field, StringComparison.OrdinalIgnoreCase)
            ? [sort is null ? usual : usual with { Descending = sort.Descending }]
            : [new SortKey<T>(Field(sortableFields, sort.Field), sort.Descending), usual];
    }

    private static Expression Bind(LambdaExpression value, ParameterExpression row) =>
        new ReplaceParameterVisitor(value.Parameters[0], row).Visit(value.Body)!;

    // left va antes que right en ese paso. Un valor que puede faltar sigue al ORDER BY de PostgreSQL: NULL al final en un ASC y al
    // principio en un DESC; el «es nulo» de la clave, que va antes, ya lo deja al final en los dos sentidos.
    private static BinaryExpression Before(Expression left, Expression right, bool descending)
    {
        var (low, high) = descending ? (right, left) : (left, right);
        if (!CanBeEmpty(left)) return Less(low, high);

        var leftEmpty = Expression.Equal(left, Expression.Constant(null, left.Type));
        var rightEmpty = Expression.Equal(right, Expression.Constant(null, right.Type));
        var bothPresent = Expression.AndAlso(Expression.Not(leftEmpty), Expression.Not(rightEmpty));
        var emptyFirst = descending
            ? Expression.AndAlso(leftEmpty, Expression.Not(rightEmpty))
            : Expression.AndAlso(Expression.Not(leftEmpty), rightEmpty);
        return Expression.OrElse(emptyFirst, Expression.AndAlso(bothPresent, Less(Present(low), Present(high))));
    }

    private static Expression Present(Expression value) =>
        Nullable.GetUnderlyingType(value.Type) is null ? value : Expression.Property(value, nameof(Nullable<int>.Value));

    // low < high entre dos valores presentes: false va antes que true; un texto o un tipo sin el operador (un Guid), con su
    // comparación, que EF traduce a «<».
    private static BinaryExpression Less(Expression low, Expression high)
    {
        var type = low.Type;
        if (type == typeof(bool)) return Expression.AndAlso(Expression.Not(low), high);
        if (type.IsPrimitive || type.GetMethod("op_LessThan", BindingFlags.Public | BindingFlags.Static, [type, type]) is not null)
            return Expression.LessThan(low, high);

        var comparison = type == typeof(string)
            ? Expression.Call(StringCompareMethod, low, high)
            : Expression.Call(low, type.GetMethod(nameof(IComparable<int>.CompareTo), [type])
                ?? throw new InvalidOperationException($"'{type}' cannot be compared to sort."), high);
        return Expression.LessThan(comparison, Expression.Constant(0));
    }

    // Una clave está vacía si le falta alguna de sus partes; null si ninguna puede faltar.
    private static Expression? Empty(Expression[] parts) => parts.Where(CanBeEmpty)
        .Select(part => (Expression)Expression.Equal(part, Expression.Constant(null, part.Type)))
        .Aggregate((Expression?)null, (all, next) => all is null ? next : Expression.OrElse(all, next));

    public static IQueryable<T> ApplySearch<T>(
        this IQueryable<T> query,
        string? search,
        params Expression<Func<T, string?>>[] searchableFields) =>
        FilterByText(query, search, entireField: false, searchableFields);

    internal static IQueryable<T> ApplyExactSearch<T>(
        this IQueryable<T> query, string search, Expression<Func<T, string?>> searchableField) =>
        FilterByText(query, search, entireField: true, searchableField);

    private static IQueryable<T> FilterByText<T>(
        IQueryable<T> query, string? search, bool entireField, params Expression<Func<T, string?>>[] searchableFields)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(searchableFields);
        if (string.IsNullOrWhiteSpace(search))
        {
            return query;
        }

        if (searchableFields.Length == 0)
        {
            throw new ArgumentException("At least one searchable field is required.", nameof(searchableFields));
        }

        var parameter = Expression.Parameter(typeof(T), "entry");
        var escaped = EscapeLike(search.Trim());
        var rawPattern = entireField ? escaped : $"%{escaped}%";
        Expression<Func<string>> patternAccessor = () => rawPattern;
        var normalizedPattern = Expression.Call(UnaccentMethod, Expression.Call(patternAccessor.Body, LowerMethod));
        var efFunctions = Expression.Property(null, typeof(EF), nameof(EF.Functions));
        Expression? predicate = null;

        foreach (var field in searchableFields)
        {
            ArgumentNullException.ThrowIfNull(field);
            var column = new ReplaceParameterVisitor(field.Parameters[0], parameter).Visit(field.Body)!;
            var normalizedColumn = Expression.Call(UnaccentMethod, Expression.Call(column, LowerMethod));
            var match = Expression.Call(LikeMethod, efFunctions, normalizedColumn,
                normalizedPattern, Expression.Constant("\\"));
            predicate = predicate is null ? match : Expression.OrElse(predicate, match);
        }

        return query.Where(Expression.Lambda<Func<T, bool>>(predicate!, parameter));
    }

    public static Task<PagedResult<T>> ToPagedResultAsync<T>(
        this IQueryable<T> query,
        PagedRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Page, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.PageSize, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Page, int.MaxValue / request.PageSize);
        return CountAndPageAsync(query, request, cancellationToken);
    }

    private static async Task<PagedResult<T>> CountAndPageAsync<T>(
        IQueryable<T> query, PagedRequest request, CancellationToken cancellationToken)
    {
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize).ToListAsync(cancellationToken);
        return new PagedResult<T>(items, request.Page, request.PageSize, totalCount);
    }

    /// <summary>Escapa los comodines de LIKE con la barra invertida, el escape de <c>ApplySearch</c>.</summary>
    internal static string EscapeLike(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);

    private sealed class ReplaceParameterVisitor(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) =>
            node == from ? to : base.VisitParameter(node);
    }

    public static Task<CursorResult<T>> ToCursorResultAsync<T>(
        this IQueryable<T> query, CursorRequest request, Expression<Func<T, DateTime>> sortUtc,
        Expression<Func<T, Guid>> id, CancellationToken cancellationToken = default) =>
        ReadCursorAsync(query, request, sortUtc, id, CursorCodec.Encode,
            after => CursorCodec.TryDecode(after, out var position) ? (position.SortUtc, position.Id) : null,
            cancellationToken);

    /// <summary>Desempata por número de secuencia, sin convertir la columna ni perder precisión.</summary>
    public static Task<CursorResult<T>> ToCursorResultAsync<T>(
        this IQueryable<T> query, CursorRequest request, Expression<Func<T, DateTime>> sortUtc,
        Expression<Func<T, long>> id, CancellationToken cancellationToken = default) =>
        ReadCursorAsync(query, request, sortUtc, id, CursorCodec.EncodeNumber, CursorCodec.DecodeNumber, cancellationToken);

    /// <summary>
    /// Recorre por cursor una lista con el orden de <see cref="ApplySort{T}"/>. El cursor lleva solo la fecha y el Id de la última
    /// fila: su valor de orden se busca en <paramref name="anchors"/>, las filas que el pedido puede ver sin sus filtros. Así el
    /// cursor no expone el texto y sigue valiendo si esa fila dejó de cumplir un filtro entre una tanda y otra.
    /// </summary>
    public static async Task<CursorResult<T>> ToSortedCursorResultAsync<T>(
        this IQueryable<T> query, IQueryable<T> anchors, CursorRequest request, SortDescriptor? sort,
        IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortableFields, SortDescriptor defaultSort,
        (Expression<Func<T, DateTime>> SortUtc, Expression<Func<T, Guid>> Id) key, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(anchors);
        ArgumentNullException.ThrowIfNull(request);
        var tieBreaker = Expression.Lambda<Func<T, object?>>(Expression.Convert(key.Id.Body, typeof(object)), key.Id.Parameters[0]);
        if (request.After is { } after)
        {
            if (!CursorCodec.TryDecode(after, out var position)) throw new InvalidCursorException();
            var row = Expression.Parameter(typeof(T), "anchor");
            Expression<Func<CursorPosition>> captured = () => position;
            var anchor = anchors.Where(Expression.Lambda<Func<T, bool>>(Expression.AndAlso(
                Expression.Equal(Bind(key.Id, row), Expression.Property(captured.Body, nameof(CursorPosition.Id))),
                Expression.Equal(Bind(key.SortUtc, row), Expression.Property(captured.Body, nameof(CursorPosition.SortUtc)))), row));
            if (!await anchor.AnyAsync(cancellationToken)) throw new InvalidCursorException();
            // Ambos lados de la comparación se resuelven en SQL, con el mismo orden que la lista.
            var precedes = SortPrecedes(sort, sortableFields, defaultSort, tieBreaker);
            var before = Expression.Lambda<Func<T, bool>>(precedes.Body, precedes.Parameters[0]);
            var later = Expression.Call(typeof(Queryable), nameof(Queryable.Any), [typeof(T)],
                anchor.Expression, Expression.Quote(before));
            query = query.Where(Expression.Lambda<Func<T, bool>>(later, precedes.Parameters[1]));
        }

        var rows = await query.ApplySort(sort, sortableFields, defaultSort, tieBreaker)
            .Take(request.Limit + 1).ToListAsync(cancellationToken);
        var hasMore = rows.Count > request.Limit;
        if (hasMore) rows.RemoveAt(request.Limit);
        return new(rows, hasMore ? CursorCodec.Encode(Accessor(key.SortUtc)(rows[^1]), Accessor(key.Id)(rows[^1])) : null, hasMore);
    }

    private static async Task<CursorResult<T>> ReadCursorAsync<T, TKey>(
        IQueryable<T> query, CursorRequest request, Expression<Func<T, DateTime>> sortUtc,
        Expression<Func<T, TKey>> id, Func<DateTime, TKey, string> encode,
        Func<string, (DateTime SortUtc, TKey Id)?> decode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(sortUtc);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentOutOfRangeException.ThrowIfLessThan(request.Limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(request.Limit, CursorRequest.MaxLimit);

        if (request.After is { } after)
        {
            if (decode(after) is not { } position)
            {
                throw new InvalidCursorException();
            }

            var parameter = Expression.Parameter(typeof(T), "entry");
            var sortValue = new ReplaceParameterVisitor(sortUtc.Parameters[0], parameter).Visit(sortUtc.Body)!;
            var idValue = new ReplaceParameterVisitor(id.Parameters[0], parameter).Visit(id.Body)!;
            var constructor = typeof(ValueTuple<DateTime, TKey>).GetConstructor([typeof(DateTime), typeof(TKey)])!;
            var row = Expression.Convert(Expression.New(constructor, sortValue, idValue), typeof(ITuple));
            var cursorSortUtc = position.SortUtc;
            var cursorId = position.Id;
            Expression<Func<ITuple>> cursorAccessor = () => ValueTuple.Create(cursorSortUtc, cursorId);
            var predicate = Expression.Call(RowLessThanMethod,
                Expression.Property(null, typeof(EF), nameof(EF.Functions)), row, cursorAccessor.Body);
            query = query.Where(Expression.Lambda<Func<T, bool>>(predicate, parameter));
        }

        var page = await query.OrderByDescending(sortUtc).ThenByDescending(id)
            .Take(request.Limit + 1).ToListAsync(cancellationToken);
        var hasMore = page.Count > request.Limit;
        if (hasMore)
        {
            page.RemoveAt(page.Count - 1);
        }

        var nextCursor = hasMore
            ? encode(Accessor(sortUtc)(page[^1]), Accessor(id)(page[^1]))
            : null;
        return new CursorResult<T>(page, nextCursor, hasMore);
    }

    private static Func<T, TResult> Accessor<T, TResult>(Expression<Func<T, TResult>> selector)
    {
        if (selector.Body is MemberExpression { Expression: ParameterExpression parameter } member
            && parameter == selector.Parameters[0])
        {
            return (Func<T, TResult>)MemberAccessors.GetOrAdd(
                new MemberKey(typeof(T), typeof(TResult), member.Member),
                static (_, expression) => expression.Compile(),
                selector);
        }

        return selector.Compile();
    }

    private static Expression<Func<T, object?>> Field<T>(IReadOnlyDictionary<string, Expression<Func<T, object?>>> sortableFields,
        string field) =>
        sortableFields.FirstOrDefault(candidate => string.Equals(candidate.Key, field, StringComparison.OrdinalIgnoreCase)).Value
        ?? throw new InvalidOperationException($"'{field}' is not in the sort whitelist.");

    // Un campo puede tener varias claves (un tipo anónimo). Está vacío si le falta alguna, y lo vacío va al final en los dos
    // sentidos: PostgreSQL solo pondría NULL primero en un DESC.
    private static IOrderedQueryable<T> OrderBy<T>(IQueryable<T> query, IOrderedQueryable<T>? ordered, SortKey<T> key,
        bool nullsLastWhenAscending)
    {
        var parameter = key.Key.Parameters[0];
        var parts = Parts(key.Key.Body);
        var empty = Empty(parts);
        if (empty is not null && (key.Descending || parts.Length > 1 || !nullsLastWhenAscending))
        {
            ordered = Then(query, ordered, Lambda<T>(empty, parameter), descending: false);
        }

        foreach (var part in parts)
        {
            ordered = Then(query, ordered, Lambda<T>(Ordinal(part), parameter), key.Descending);
        }

        return ordered ?? throw new InvalidOperationException("A sort key has no parts.");
    }

    private static IOrderedQueryable<T> Then<T>(IQueryable<T> query, IOrderedQueryable<T>? ordered,
        Expression<Func<T, object?>> key, bool descending) =>
        ordered is null
            ? descending ? query.OrderByDescending(key) : query.OrderBy(key)
            : descending ? ordered.ThenByDescending(key) : ordered.ThenBy(key);

    private static Expression[] Parts(Expression body)
    {
        var unwrapped = body is UnaryExpression { NodeType: ExpressionType.Convert or ExpressionType.ConvertChecked } convert
            ? convert.Operand
            : body;

        return unwrapped is NewExpression { Members: not null } anonymous ? [.. anonymous.Arguments] : [unwrapped];
    }

    private static bool CanBeEmpty(Expression part) => !part.Type.IsValueType || Nullable.GetUnderlyingType(part.Type) is not null;

    // Un enum ordena por el orden en que se declaró (el de su circuito) con un CASE: guardado como texto, la columna sola
    // ordenaría sus nombres en inglés por el abecedario.
    private static Expression Ordinal(Expression part)
    {
        var type = Nullable.GetUnderlyingType(part.Type) ?? part.Type;
        if (!type.IsEnum)
        {
            return part;
        }

        var values = Enum.GetValues(type);
        Expression ordinal = Expression.Constant(values.Length);
        for (var index = values.Length - 1; index >= 0; index--)
        {
            ordinal = Expression.Condition(Expression.Equal(part, Expression.Constant(values.GetValue(index), part.Type)),
                Expression.Constant(index), ordinal);
        }

        return ordinal;
    }

    private static Expression<Func<T, object?>> Lambda<T>(Expression body, ParameterExpression parameter) =>
        Expression.Lambda<Func<T, object?>>(body.Type == typeof(object) ? body : Expression.Convert(body, typeof(object)), parameter);

    private sealed record SortKey<T>(Expression<Func<T, object?>> Key, bool Descending);

    private readonly record struct MemberKey(Type SourceType, Type ResultType, MemberInfo Member);
}
