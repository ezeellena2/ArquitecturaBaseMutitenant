using System.Data.Common;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Graba cada comando SQL que corre dentro de un pedido HTTP a <c>/api</c>, con sus parámetros, para medir cuántas
/// consultas hace una ruta (<see cref="ConstantQueryCount"/>). Lo que corre fuera de un pedido (trabajos de fondo, la
/// preparación de datos) no cuenta. Se suma a un host propio con <see cref="Attach"/>. Con <see cref="ExplainPlans"/>, además
/// guarda el plan de cada <c>SELECT</c> (KAN-724).
/// </summary>
internal sealed class RequestSqlRecorder : DbCommandInterceptor
{
    private readonly List<Command> commands = [];
    private readonly HttpContextAccessor http = new();

    /// <summary>Un host de la misma base que <paramref name="factory"/> cuyo contexto pasa por este grabador.</summary>
    internal WebApplicationFactory<Program> Attach(WebApplicationFactory<Program> factory) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<ApplicationDbContext>(options => options.AddInterceptors(this))));

    /// <summary>Devuelve lo grabado desde la última llamada y empieza de cero.</summary>
    internal Command[] Take()
    {
        lock (commands)
        {
            Command[] result = [.. commands];
            commands.Clear();
            return result;
        }
    }

    /// <summary>
    /// Mientras está prendido, cada <c>SELECT</c> grabado guarda su plan (<c>EXPLAIN (FORMAT JSON, VERBOSE)</c>), pedido antes de
    /// correrlo en la misma conexión: con el rol de la app, la organización y RLS. El recorrido secuencial queda apagado
    /// (<c>enable_seqscan = off</c>), así con pocas filas PostgreSQL elige como con volumen y un <c>Seq Scan</c> quiere decir
    /// que ningún índice sirve (<see cref="GrowingTableIndexPlan"/>).
    /// </summary>
    internal bool ExplainPlans { get; set; }

    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result)
    {
        Record(command, eventData, ExplainAsync(command, CancellationToken.None).GetAwaiter().GetResult());
        return result;
    }

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData, await ExplainAsync(command, cancellationToken));
        return result;
    }

    public override InterceptionResult<object> ScalarExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<object> result)
    {
        Record(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData);
        return ValueTask.FromResult(result);
    }

    public override InterceptionResult<int> NonQueryExecuting(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result)
    {
        Record(command, eventData);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Record(command, eventData);
        return ValueTask.FromResult(result);
    }

    /// <summary>
    /// Las tablas de las entidades marcadas con <see cref="IGrowsWithoutBound"/>, en la forma <c>esquema."Tabla"</c> del SQL de
    /// EF. Salen del modelo del contexto que ejecutó el primer comando grabado (KAN-726).
    /// </summary>
    internal IReadOnlySet<string> GrowingTables => growingTables ?? new HashSet<string>(StringComparer.Ordinal);

    private HashSet<string>? growingTables;

    private void Record(DbCommand command, CommandEventData eventData, string? plan = null)
    {
        if (!InRequest) return;
        if (growingTables is null && eventData.Context is { } context) growingTables = GrowingTablesOf(context.Model);

        lock (commands)
            commands.Add(new(command.CommandText,
                [.. command.Parameters.Cast<NpgsqlParameter>().Select(parameter => parameter.Clone())], plan));
    }

    private bool InRequest => http.HttpContext?.Request.Path.StartsWithSegments("/api") == true;

    private async Task<string?> ExplainAsync(DbCommand command, CancellationToken ct)
    {
        if (!ExplainPlans || !InRequest || command.Connection is not NpgsqlConnection connection || !IsQuery(command.CommandText))
            return null;

        var transaction = command.Transaction as NpgsqlTransaction;
        indexedColumns ??= await IndexedColumnsAsync(connection, transaction, ct);
        await RunAsync(connection, transaction, "SET enable_seqscan = off", ct);
        try
        {
            await using var explain = new NpgsqlCommand("EXPLAIN (FORMAT JSON, VERBOSE) " + command.CommandText, connection, transaction);
            foreach (var parameter in command.Parameters.Cast<NpgsqlParameter>()) explain.Parameters.Add(parameter.Clone());
            return (string?)await explain.ExecuteScalarAsync(ct);
        }
        finally
        {
            await RunAsync(connection, transaction, "RESET enable_seqscan", CancellationToken.None);
        }
    }

    /// <summary>
    /// Por tabla (<c>esquema."Tabla"</c>), las columnas con las que un índice válido y disponible encuentra filas de una
    /// organización: la segunda clave de cada índice que empieza por <c>TenantId</c> y la primera de los demás. Un índice parcial
    /// cuenta solo cuando su predicado queda lógicamente implicado por buscar esa columna por igualdad (es decir, exige únicamente
    /// <c>IS NOT NULL</c> sobre la propia columna buscada o sobre <c>TenantId</c>); se excluyen <c>IS NULL</c>, condiciones sobre
    /// otras columnas o claves posteriores, predicados compuestos con ramas no garantizadas e índices inválidos o no disponibles
    /// (KAN-724, KAN-852).
    /// </summary>
    internal IReadOnlyDictionary<string, HashSet<string>> IndexedColumns =>
        indexedColumns ?? new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

    private Dictionary<string, HashSet<string>>? indexedColumns;

    internal static async Task<Dictionary<string, HashSet<string>>> IndexedColumnsAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("""
            SELECT format('%s.%I',
                          CASE WHEN n.oid = pg_catalog.pg_my_temp_schema() THEN 'pg_temp' ELSE n.nspname END,
                          t.relname),
                   first.attname,
                   second.attname,
                   pg_catalog.pg_get_expr(i.indpred, i.indrelid)
            FROM pg_catalog.pg_index i
            JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
            JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
            JOIN pg_catalog.pg_class ix ON ix.oid = i.indexrelid
            JOIN pg_catalog.pg_am am ON am.oid = ix.relam
            JOIN pg_catalog.pg_attribute first ON i.indnkeyatts >= 1
                AND first.attrelid = t.oid AND first.attnum = i.indkey[0] AND NOT first.attisdropped
            LEFT JOIN pg_catalog.pg_attribute second ON i.indnkeyatts >= 2
                AND second.attrelid = t.oid AND second.attnum = i.indkey[1] AND NOT second.attisdropped
            WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast')
              AND (n.oid = pg_catalog.pg_my_temp_schema() OR n.nspname !~ '^pg_(toast_)?temp_')
              AND i.indisvalid
              AND i.indisready
              AND i.indislive
              AND am.amname IN ('btree', 'hash')
            """, connection, transaction);
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        await using var reader = await query.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var first = reader.GetString(1);
            var target = first == "TenantId"
                ? await reader.IsDBNullAsync(2, ct) ? null : reader.GetString(2)
                : first;
            if (target is null) continue;
            var predicate = await reader.IsDBNullAsync(3, ct) ? null : reader.GetString(3);
            if (!PredicateImpliedByLookup(predicate, first, target)) continue;
            var table = reader.GetString(0);
            if (!result.TryGetValue(table, out var columns)) result[table] = columns = new(StringComparer.Ordinal);
            columns.Add(target);
        }

        return result;
    }

    private static bool PredicateImpliedByLookup(string? predicate, string firstColumn, string targetColumn)
    {
        if (predicate is null) return true;
        var text = UnwrapParentheses(predicate.AsSpan().Trim());
        var orParts = SplitTopLevel(text, " OR ");
        if (orParts.Count > 1)
        {
            foreach (var part in orParts)
                if (PredicateImpliedByLookup(part, firstColumn, targetColumn)) return true;
            return false;
        }

        var andParts = SplitTopLevel(text, " AND ");
        if (andParts.Count > 1)
        {
            foreach (var part in andParts)
                if (!PredicateImpliedByLookup(part, firstColumn, targetColumn)) return false;
            return true;
        }

        const string suffix = " IS NOT NULL";
        if (!text.EndsWith(suffix, StringComparison.Ordinal)) return false;
        var columnExpr = UnwrapParentheses(text[..^suffix.Length].Trim());
        if (columnExpr.IsEmpty) return false;
        var column = UnquoteIdentifier(columnExpr);
        return column is not null
            && (string.Equals(column, targetColumn, StringComparison.Ordinal)
                || firstColumn == "TenantId" && string.Equals(column, "TenantId", StringComparison.Ordinal));
    }

    private static ReadOnlySpan<char> UnwrapParentheses(ReadOnlySpan<char> span)
    {
        while (span.Length >= 2 && span[0] == '(' && span[^1] == ')' && ClosesAtEnd(span))
            span = span[1..^1].Trim();
        return span;
    }

    private static bool ClosesAtEnd(ReadOnlySpan<char> span)
    {
        var depth = 0;
        var quote = '\0';
        for (var index = 0; index < span.Length; index++)
        {
            var ch = span[index];
            if (quote != '\0')
            {
                if (ch == quote) quote = '\0';
                continue;
            }

            if (ch is '\'' or '"') quote = ch;
            else if (ch == '(') depth++;
            else if (ch == ')' && --depth == 0) return index == span.Length - 1;
        }

        return false;
    }

    private static List<string> SplitTopLevel(ReadOnlySpan<char> span, string separator)
    {
        var parts = new List<string>();
        var depth = 0;
        var quote = '\0';
        var start = 0;
        for (var index = 0; index < span.Length; index++)
        {
            var ch = span[index];
            if (quote != '\0')
            {
                if (ch == quote) quote = '\0';
                continue;
            }

            if (ch is '\'' or '"') quote = ch;
            else if (ch == '(') depth++;
            else if (ch == ')') depth--;
            else if (depth == 0 && index + separator.Length <= span.Length
                && span.Slice(index, separator.Length).Equals(separator.AsSpan(), StringComparison.Ordinal))
            {
                parts.Add(span[start..index].ToString());
                index += separator.Length - 1;
                start = index + 1;
            }
        }

        parts.Add(span[start..].ToString());
        return parts;
    }

    private static string? UnquoteIdentifier(ReadOnlySpan<char> span)
    {
        if (span.Length >= 2 && span[0] == '"' && span[^1] == '"')
        {
            var inner = span[1..^1];
            for (var index = 0; index < inner.Length; index++)
            {
                if (inner[index] != '"') continue;
                if (index + 1 >= inner.Length || inner[index + 1] != '"') return null;
                index++;
            }

            return inner.ToString().Replace("\"\"", "\"", StringComparison.Ordinal);
        }

        foreach (var ch in span)
            if (!char.IsLetterOrDigit(ch) && ch != '_') return null;
        return span.ToString();
    }

    private static async Task RunAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken ct)
    {
        await using var setting = new NpgsqlCommand(sql, connection, transaction);
        await setting.ExecuteNonQueryAsync(ct);
    }

    // Un SELECT o un WITH, después de los comentarios que agrega TagWith.
    private static bool IsQuery(string sql)
    {
        var text = sql.TrimStart();
        while (text.StartsWith("--", StringComparison.Ordinal))
            text = text[(text.IndexOf('\n', StringComparison.Ordinal) is var end and >= 0 ? end + 1 : text.Length)..].TrimStart();
        return text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || text.StartsWith("WITH", StringComparison.OrdinalIgnoreCase);
    }

    private static HashSet<string> GrowingTablesOf(IModel model) =>
    [
        .. model.GetEntityTypes()
            .Where(entity => typeof(IGrowsWithoutBound).IsAssignableFrom(entity.ClrType) && entity.GetTableName() is not null)
            .Select(entity => $"{entity.GetSchema() ?? "public"}.\"{entity.GetTableName()}\""),
    ];

    internal sealed record Command(string Sql, NpgsqlParameter[] Parameters, string? Plan = null);
}
