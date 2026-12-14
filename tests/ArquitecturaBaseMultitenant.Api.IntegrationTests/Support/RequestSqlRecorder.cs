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
    /// Por tabla (<c>esquema."Tabla"</c>), las columnas con las que un índice encuentra filas de una organización: la segunda de
    /// cada índice que empieza por <c>TenantId</c> y la primera de los demás. Un índice parcial cuenta solo si su <c>WHERE</c> son
    /// <c>IS [NOT] NULL</c>, que la propia búsqueda por esa columna ya implica; uno que compara valores (el de <c>AuditEntries</c>, solo
    /// para invitaciones) puede no servir a la consulta y no cuenta. Tampoco cuenta el que pide <c>IS NOT NULL</c> de una columna
    /// posterior de su clave, el único «cuando hay valor» de <c>(TenantId, ExecutionId, UserId)</c>: buscar por la columna
    /// anterior sola no lo implica y PostgreSQL no lo puede usar (KAN-852). Se lee del catálogo con el primer plan (KAN-724).
    /// </summary>
    internal IReadOnlyDictionary<string, HashSet<string>> IndexedColumns =>
        indexedColumns ?? new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

    private Dictionary<string, HashSet<string>>? indexedColumns;

    internal static async Task<Dictionary<string, HashSet<string>>> IndexedColumnsAsync(NpgsqlConnection connection,
        NpgsqlTransaction? transaction, CancellationToken ct)
    {
        await using var query = new NpgsqlCommand("""
            SELECT format('%s.%I', n.nspname, t.relname),
                   CASE WHEN first.attname = 'TenantId' THEN second.attname ELSE first.attname END
            FROM pg_catalog.pg_index i
            JOIN pg_catalog.pg_class t ON t.oid = i.indrelid
            JOIN pg_catalog.pg_namespace n ON n.oid = t.relnamespace
            JOIN pg_catalog.pg_attribute first ON first.attrelid = t.oid AND first.attnum = i.indkey[0]
            LEFT JOIN pg_catalog.pg_attribute second ON second.attrelid = t.oid AND second.attnum = i.indkey[1]
            WHERE n.nspname NOT IN ('pg_catalog', 'information_schema')
              AND (i.indpred IS NULL OR pg_catalog.pg_get_expr(i.indpred, i.indrelid) !~ '(=|<|>|ANY|LIKE)')
              AND NOT EXISTS (
                  SELECT 1
                  FROM unnest(i.indkey::int2[]) WITH ORDINALITY AS key(attnum, position)
                  JOIN pg_catalog.pg_attribute later ON later.attrelid = t.oid AND later.attnum = key.attnum
                  WHERE key.position > CASE WHEN first.attname = 'TenantId' THEN 2 ELSE 1 END
                    AND strpos(pg_catalog.pg_get_expr(i.indpred, i.indrelid), quote_ident(later.attname) || ' IS NOT NULL') > 0)
            """, connection, transaction);
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        await using var reader = await query.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            if (await reader.IsDBNullAsync(1, ct)) continue;
            var table = reader.GetString(0);
            if (!result.TryGetValue(table, out var columns)) result[table] = columns = new(StringComparer.Ordinal);
            columns.Add(reader.GetString(1));
        }

        return result;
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
