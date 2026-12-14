using System.Text.Json;
using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Un listado lee las tablas que crecen sin fin (<c>IGrowsWithoutBound</c>) por un índice que sirve a su consulta (KAN-724,
/// <c>docs/rules/rendimiento.md</c>). Que el índice exista no alcanza: un filtro con una función o una columna sin índice hacen
/// que PostgreSQL recorra todas las filas de la organización y filtre después. <see cref="ConstantQueryCount"/> pide el plan de
/// cada <c>SELECT</c> de la página grande (<see cref="RequestSqlRecorder.ExplainPlans"/>), con el rol de la app, RLS y el
/// recorrido secuencial apagado. Rompe una lectura entera (<see cref="FullReads"/>) de una tabla de la lista fuera de
/// <see cref="Baseline"/>.
/// </summary>
internal static partial class GrowingTableIndexPlan
{
    /// <summary>El techo de <see cref="Baseline"/>: baja a su cantidad nueva en el mismo commit que saca una ruta.</summary>
    internal const int BaselineCeiling = 5;

    /// <summary>
    /// Las rutas que el 2026-12-13 leían entera una tabla que crece sin fin, con esas tablas. Solo baja: la ruta cuya consulta
    /// pasa a tener índice sale de acá en el mismo commit (su test lo exige).
    /// </summary>
    internal static readonly Dictionary<string, string[]> Baseline = new(StringComparer.Ordinal)
    {
        ["GET /api/me/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        ["GET /api/organization/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        ["GET /api/organization/forms/pending"] = ["tenant.\"FormRecords\""],
        ["GET /api/platform/assistant/conversations"] = ["platform.\"PlatformAssistantConversations\"", "platform.\"PlatformAssistantMessages\""],
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/people"] = ["platform.\"PlatformWhatsAppChats\""],
    };

    /// <summary>
    /// Las tablas de la lista que el plan <paramref name="planJson"/> (<c>EXPLAIN (FORMAT JSON, VERBOSE)</c>) lee enteras, en la
    /// forma <c>esquema."Tabla"</c>: un <c>Seq Scan</c>, un índice recorrido sin condición, o uno cuya única condición es la
    /// organización (la de RLS) y que después filtra por igualdad solo columnas que ningún índice de <paramref name="indexed"/>
    /// sirve. Con pocas filas PostgreSQL toma cualquier índice que empiece por <c>TenantId</c>; por eso la última regla mira el
    /// catálogo y no el índice elegido.
    /// </summary>
    internal static string[] FullReads(string planJson, IReadOnlySet<string> growingTables,
        IReadOnlyDictionary<string, HashSet<string>> indexed)
    {
        using var plan = JsonDocument.Parse(planJson);
        return
        [
            .. Nodes(plan.RootElement[0].GetProperty("Plan"))
                .Where(node => node.TryGetProperty("Relation Name", out _))
                .Select(node => (Node: node, Table: TableOf(node)))
                .Where(scan => growingTables.Contains(scan.Table) && ReadsEverything(scan.Node, indexed.GetValueOrDefault(scan.Table)))
                .Select(scan => scan.Table)
                .Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Falla si la ruta lee entera una tabla que crece sin fin fuera de su línea base, nombrando la tabla y la consulta, o si ya
    /// no lo hace y sigue en la línea base.
    /// </summary>
    internal static void Assert(string route, IReadOnlyList<RequestSqlRecorder.Command> commands, IReadOnlySet<string> growingTables,
        IReadOnlyDictionary<string, HashSet<string>> indexed)
    {
        var explained = commands.Where(command => command.Plan is not null).ToArray();
        Xunit.Assert.True(explained.Length > 0, $"{route}: la página grande no pidió ningún plan.");
        Xunit.Assert.True(indexed.Count > 0, $"{route}: el grabador no leyó los índices del catálogo.");
        var reads = explained
            .SelectMany(command => FullReads(command.Plan!, growingTables, indexed).Select(table => (Table: table, command.Sql)))
            .ToArray();
        var listed = Baseline.GetValueOrDefault(route) ?? [];
        var unexpected = reads.Where(read => !listed.Contains(read.Table, StringComparer.Ordinal)).ToArray();
        Xunit.Assert.True(unexpected.Length == 0, unexpected.Length == 0 ? null
            : $"{route} lee entera {unexpected[0].Table}, una tabla que crece sin fin: ningún índice sirve a esta consulta más allá "
              + "de la organización (docs/rules/rendimiento.md). La línea base de GrowingTableIndexPlan no se agranda.\n"
              + unexpected[0].Sql[..Math.Min(unexpected[0].Sql.Length, 1500)]);
        var fixedTables = listed.Where(table => !reads.Any(read => read.Table == table)).ToArray();
        Xunit.Assert.True(fixedTables.Length == 0,
            $"{route} ya no lee entera {string.Join(", ", fixedTables)}: sacala de GrowingTableIndexPlan.Baseline y bajá BaselineCeiling.");
    }

    private static string TableOf(JsonElement node) =>
        $"{(node.TryGetProperty("Schema", out var schema) ? schema.GetString() : "public")}.\"{node.GetProperty("Relation Name").GetString()}\"";

    private static bool ReadsEverything(JsonElement node, HashSet<string>? indexed) =>
        node.GetProperty("Node Type").GetString() switch
        {
            "Seq Scan" => true,
            "Index Scan" or "Index Only Scan" => !node.TryGetProperty("Index Cond", out var condition)
                || OnlyTheOrganization(condition) && FiltersAnUnindexedColumn(node, indexed),
            "Bitmap Heap Scan" => node.TryGetProperty("Recheck Cond", out var recheck)
                && OnlyTheOrganization(recheck) && FiltersAnUnindexedColumn(node, indexed),
            _ => false,
        };

    // La condición de RLS sola: «(a."TenantId" = …)», sin otra columna.
    private static bool OnlyTheOrganization(JsonElement condition) =>
        condition.GetString() is { } text
        && text.Contains("\"TenantId\" = ", StringComparison.Ordinal)
        && !text.Contains(" AND ", StringComparison.Ordinal)
        && !text.Contains(" OR ", StringComparison.Ordinal);

    // Un filtro que busca por igualdad, y ninguna de sus columnas tiene un índice que la sirva: con volumen, la base recorre
    // todas las filas de la organización para encontrarlas. Si una sí lo tiene, PostgreSQL lo usa y filtra el resto adentro. Un
    // filtro sin igualdades (un indicador, un rango) acompaña a un índice de orden y no cuenta.
    private static bool FiltersAnUnindexedColumn(JsonElement node, HashSet<string>? indexed)
    {
        if (!node.TryGetProperty("Filter", out var filter) || filter.GetString() is not { } text) return false;
        var columns = EqualityPattern().Matches(text).Select(match => match.Groups["column"].Value).ToArray();
        return columns.Length > 0 && !columns.Any(column => indexed?.Contains(column) == true);
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement node) =>
        node.TryGetProperty("Plans", out var children)
            ? [node, .. children.EnumerateArray().SelectMany(Nodes)]
            : [node];

    // «a."Columna" = …», «(a."Columna")::text = …» o «a."Columna" = ANY (…)».
    [GeneratedRegex(@"\w+\.""(?<column>[^""]+)""\)?(?:::[\w ]+?)?\s=\s", RegexOptions.CultureInvariant)]
    private static partial Regex EqualityPattern();
}
