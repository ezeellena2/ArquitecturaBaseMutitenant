using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

/// <summary>
/// Un listado sobre una tabla que crece sin fin (<c>IGrowsWithoutBound</c>) no cuenta todas las filas ni salta las anteriores
/// (KAN-726, <c>docs/rules/rendimiento.md</c>): usa <c>ToCursorResultAsync</c> o un conteo con tope. Lo mira
/// <see cref="ConstantQueryCount"/> en cada ruta paginada, sobre las consultas de la página grande: un <c>count(*)</c> o un
/// <c>OFFSET</c> cuya tabla principal es una de la lista rompe, salvo que la ruta esté en <see cref="Baseline"/>, que solo baja.
/// </summary>
internal static partial class GrowingTablePaging
{
    /// <summary>El techo de <see cref="Baseline"/>: baja a su cantidad nueva en el mismo commit que saca una ruta.</summary>
    internal const int BaselineCeiling = 12;

    /// <summary>
    /// Las rutas que el 2026-12-13 contaban o saltaban filas de una tabla que crece sin fin, con la tabla. Solo baja: la ruta
    /// que pasa a cursor o a conteo con tope sale de acá en el mismo commit (su test lo exige). Una de un módulo retirado deja
    /// de contar.
    /// </summary>
    internal static readonly Dictionary<string, string> Baseline = new(StringComparer.Ordinal)
    {
        ["GET /api/organization/audit/actors/paged"] = "tenant.\"AuditEntries\"",
        ["GET /api/organization/forms/catalogs/sample-contacts"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/forms/catalogs/sources/contacts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/integrations/{id}/feedback"] = "tenant.\"IntegrationFeedback\"",
        ["GET /api/organization/whatsapp/broadcasts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/whatsapp/contacts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/whatsapp/contacts/{id}/conversations"] = "tenant.\"WhatsAppChats\"",
        ["POST /api/organization/forms/documents/search"] = "tenant.\"FormDocuments\"",
        ["POST /api/organization/forms/{id}/own-records/facet-options"] = "tenant.\"FormRecordValues\"",
        ["POST /api/organization/forms/{id}/own-records/search"] = "tenant.\"FormRecords\"",
        ["POST /api/organization/forms/{id}/records/facet-options"] = "tenant.\"FormRecords\"",
        ["POST /api/organization/forms/{id}/records/search"] = "tenant.\"FormRecords\"",
    };

    /// <summary>Las tablas de la lista que cuenta o salta <paramref name="commands"/>, en la forma <c>esquema."Tabla"</c>.</summary>
    internal static string[] Offenses(IEnumerable<string> commands, IReadOnlySet<string> growingTables) =>
    [
        .. commands
            .Where(sql => CountPattern().IsMatch(sql) && !CountsABoundedInput(sql) || OffsetPattern().IsMatch(sql))
            .Select(MainTable)
            .Where(table => table is not null && growingTables.Contains(table))
            .Select(table => table!)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Falla si la ruta cuenta o salta una tabla que crece sin fin fuera de su línea base, o si ya no lo hace y sigue ahí.</summary>
    internal static void Assert(string route, IEnumerable<string> commands, IReadOnlySet<string> growingTables)
    {
        Xunit.Assert.True(growingTables.Count > 0, $"{route}: el grabador no vio las tablas que crecen sin fin del modelo.");
        var offenses = Offenses(commands, growingTables);
        var listed = Baseline.TryGetValue(route, out var table) ? table : null;
        var unexpected = offenses.Where(offense => !string.Equals(offense, listed, StringComparison.Ordinal)).ToArray();
        Xunit.Assert.True(unexpected.Length == 0,
            $"{route} cuenta todas las filas o salta las anteriores de {string.Join(", ", unexpected)}, una tabla que crece sin fin: "
            + "usá ToCursorResultAsync o un conteo con tope (docs/rules/rendimiento.md). La línea base de GrowingTablePaging no se agranda.");
        Xunit.Assert.True(listed is null || offenses.Contains(listed, StringComparer.Ordinal),
            $"{route} ya no cuenta ni salta {listed}: sacala de GrowingTablePaging.Baseline y bajá BaselineCeiling.");
    }

    // La tabla del FROM de primer nivel: una subconsulta del SELECT (un conteo correlacionado, por ejemplo) no cuenta, y una
    // tabla derivada (FROM (SELECT …) AS s), como la que arma EF al paginar con Include, se sigue hacia adentro.
    internal static string? MainTable(string sql)
    {
        var from = TopLevelKeyword(sql, "FROM");
        if (from < 0) return null;
        var rest = sql[(from + 4)..].TrimStart();
        if (rest.StartsWith('(')) return MainTable(rest[1..Closing(rest)]);
        var match = TablePattern().Match(rest);
        return match.Success ? $"{match.Groups["schema"].Value}.\"{match.Groups["table"].Value}\"" : null;
    }

    // Un conteo con tope (query.Take(1001).CountAsync()): cuenta una tabla derivada cuyo SELECT de primer nivel lleva LIMIT. Es
    // el remedio de la regla. Un LIMIT puesto sobre el resultado del agregado no acota lo que se cuenta.
    internal static bool CountsABoundedInput(string sql)
    {
        var from = TopLevelKeyword(sql, "FROM");
        if (from < 0) return false;
        var rest = sql[(from + 4)..].TrimStart();
        return rest.StartsWith('(') && TopLevelKeyword(rest[1..Closing(rest)], "LIMIT") >= 0;
    }

    // La posición de la primera palabra clave fuera de paréntesis, o -1.
    private static int TopLevelKeyword(string sql, string keyword)
    {
        var depth = 0;
        for (var index = 0; index < sql.Length; index++)
        {
            if (sql[index] == '(') depth++;
            else if (sql[index] == ')') depth--;
            else if (depth == 0 && IsKeywordAt(sql, index, keyword)) return index;
        }

        return -1;
    }

    private static bool IsKeywordAt(string sql, int index, string keyword) =>
        string.Compare(sql, index, keyword, 0, keyword.Length, StringComparison.OrdinalIgnoreCase) == 0
        && (index == 0 || !char.IsLetterOrDigit(sql[index - 1]) && sql[index - 1] != '_')
        && (index + keyword.Length >= sql.Length || !char.IsLetterOrDigit(sql[index + keyword.Length]));

    // La posición del paréntesis que cierra el que abre rest[0].
    private static int Closing(string rest)
    {
        var depth = 0;
        for (var index = 0; index < rest.Length; index++)
        {
            if (rest[index] == '(') depth++;
            else if (rest[index] == ')' && --depth == 0) return index;
        }

        return rest.Length;
    }

    [GeneratedRegex(@"^\s*SELECT\s+count\(\*\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountPattern();

    [GeneratedRegex(@"\bOFFSET\s+@", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OffsetPattern();

    [GeneratedRegex(@"^(?<schema>\w+)\.""(?<table>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex TablePattern();
}
