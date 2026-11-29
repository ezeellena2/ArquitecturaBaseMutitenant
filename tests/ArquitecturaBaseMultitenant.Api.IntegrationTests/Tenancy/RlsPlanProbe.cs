using System.Globalization;
using System.Text.Json;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Tenancy;

/// <summary>
/// Mide con <c>EXPLAIN (ANALYZE, BUFFERS)</c>, como <c>mt_app</c>, una consulta bajo RLS sobre la copia de una tabla real
/// (KAN-123). La copia sale de <c>CREATE TABLE … (LIKE … INCLUDING ALL)</c>: tiene las columnas, las restricciones y los
/// índices que dejaron las migraciones, sin políticas, triggers ni claves foráneas, que la prueba pone con <c>RlsSql</c>.
/// </summary>
internal static class RlsPlanProbe
{
    /// <summary>
    /// Copia la tabla real, comprueba que la copia quedó con los mismos índices y devuelve, por cada índice de la copia, el
    /// nombre del índice real del que salió.
    /// </summary>
    internal static async Task<IReadOnlyDictionary<string, string>> CopyTableAsync(
        NpgsqlConnection admin, string schema, string source, string copy, CancellationToken ct)
    {
        await using (var create = new NpgsqlCommand(
            $"""CREATE TABLE "{schema}"."{copy}" (LIKE "{schema}"."{source}" INCLUDING ALL);""", admin))
            await create.ExecuteNonQueryAsync(ct);

        var real = await IndexShapesAsync(admin, schema, source, ct);
        var copied = await IndexShapesAsync(admin, schema, copy, ct);
        Assert.NotEmpty(real);
        Assert.Equal(real.Select(index => index.Shape), copied.Select(index => index.Shape));
        return copied.Zip(real).ToDictionary(pair => pair.First.Name, pair => pair.Second.Name, StringComparer.Ordinal);
    }

    internal static async Task<RlsPlan> ExplainAsync(
        NpgsqlConnection connection,
        string label,
        string relation,
        IReadOnlyDictionary<string, string> realIndexNames,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand("EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + sql, connection);
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);

        var raw = (string)(await command.ExecuteScalarAsync(ct))!;
        using var document = JsonDocument.Parse(raw);
        var top = document.RootElement[0];
        return new RlsPlan(label, relation, realIndexNames, top.GetProperty("Plan").Clone(),
            top.GetProperty("Execution Time").GetDouble(), raw);
    }

    /// <summary>Cada índice como lo ve el planificador, sin su nombre ni el de la tabla: único o no, método, columnas y filtro.</summary>
    private static async Task<(string Name, string Shape)[]> IndexShapesAsync(
        NpgsqlConnection connection, string schema, string table, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("""
            SELECT ic.relname, pg_get_indexdef(i.indexrelid)
            FROM pg_index i
            JOIN pg_class ic ON ic.oid = i.indexrelid
            JOIN pg_class t ON t.oid = i.indrelid
            JOIN pg_namespace n ON n.oid = t.relnamespace
            WHERE n.nspname = @schema AND t.relname = @table
            """, connection);
        command.Parameters.AddWithValue("schema", schema);
        command.Parameters.AddWithValue("table", table);

        var shapes = new List<(string Name, string Shape)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var definition = reader.GetString(1);
            var unique = definition.StartsWith("CREATE UNIQUE INDEX ", StringComparison.Ordinal) ? "UNIQUE" : "INDEX";
            shapes.Add((reader.GetString(0), unique + definition[definition.IndexOf(" USING ", StringComparison.Ordinal)..]));
        }

        return [.. shapes.OrderBy(index => index.Shape, StringComparer.Ordinal)];
    }
}

/// <summary>El plan medido de una consulta y lo que se afirma sobre la tabla que lee.</summary>
internal sealed record RlsPlan(
    string Label,
    string Relation,
    IReadOnlyDictionary<string, string> RealIndexNames,
    JsonElement Root,
    double ExecutionMs,
    string Raw)
{
    private const string ActiveTenant = "current_setting('app.tenant_id'";

    /// <summary>Las filas que leyeron los nodos de la tabla: las que devolvieron y las que descartó un filtro o una revisión.</summary>
    public double RowsTouched => OnRelation().Sum(node =>
        (Number(node, "Actual Rows") + Number(node, "Rows Removed by Filter") + Number(node, "Rows Removed by Index Recheck"))
        * (node.TryGetProperty("Actual Loops", out var loops) ? loops.GetDouble() : 1d));

    public string Summary => string.Create(CultureInfo.InvariantCulture,
        $"[{Label}] {RowsTouched:0} filas leídas de {Relation}; {string.Join(" > ", Nodes(Root).Select(Describe))}; "
        + $"{ExecutionMs:0.###} ms; buffers {Number(Root, "Shared Hit Blocks"):0} en caché + {Number(Root, "Shared Read Blocks"):0} leídos");

    /// <summary>Sin recorrido secuencial de la tabla y con un tope de filas leídas.</summary>
    public void AssertBounded(int maxRowsTouched)
    {
        Assert.False(OnRelation().Any(node => Text(node, "Node Type") == "Seq Scan"),
            $"{Label}: cayó en Seq Scan sobre {Relation}.\n{Raw}");
        Assert.True(RowsTouched <= maxRowsTouched,
            $"{Label}: leyó {RowsTouched} filas de {Relation} (máximo {maxRowsTouched}).\n{Raw}");
    }

    /// <summary>El filtro de la política (el tenant activo) es la condición del índice en cada nodo que lee la tabla.</summary>
    public void AssertPolicyReachesIndex()
    {
        var scans = OnRelation().ToArray();
        Assert.NotEmpty(scans);
        Assert.All(scans, node => Assert.True(
            (Text(node, "Index Cond") + Text(node, "Recheck Cond")).Contains(ActiveTenant, StringComparison.Ordinal),
            $"{Label}: {Text(node, "Node Type")} sobre {Relation} no usa el tenant activo como condición del índice.\n{Raw}"));
    }

    private IEnumerable<JsonElement> OnRelation() =>
        Nodes(Root).Where(node => Text(node, "Relation Name") == Relation);

    private static IEnumerable<JsonElement> Nodes(JsonElement node)
    {
        yield return node;
        if (!node.TryGetProperty("Plans", out var children)) yield break;
        foreach (var child in children.EnumerateArray())
        {
            foreach (var nested in Nodes(child)) yield return nested;
        }
    }

    /// <summary>El nodo con el nombre del índice real del que salió la copia que usó.</summary>
    private string Describe(JsonElement node)
    {
        var type = Text(node, "Node Type");
        if (Text(node, "Scan Direction") == "Backward") type += " Backward";
        if (Text(node, "Index Name") is { Length: > 0 } index) type += " using " + RealIndexNames.GetValueOrDefault(index, index);
        return string.Create(CultureInfo.InvariantCulture, $"{type} ({Number(node, "Actual Rows"):0})");
    }

    private static string Text(JsonElement node, string property) =>
        node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString()! : string.Empty;

    private static double Number(JsonElement node, string property) =>
        node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetDouble() : 0d;
}
