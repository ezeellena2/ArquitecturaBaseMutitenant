using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;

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
        // KAN-845: filtra AssistantConversations por OwnerUserId y Access con índice solo en AssistantConversationActivities;
        // se retira al indexar (TenantId, OwnerUserId, Access) o entrar por Activity.
        ["GET /api/me/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        ["GET /api/organization/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        // KAN-845: filtra FormRecords por State = 'PendingApproval' sin índice por estado; se retira con el índice parcial pendiente.
        ["GET /api/organization/forms/pending"] = ["tenant.\"FormRecords\""],
        // KAN-845 / KAN-852: PlatformAssistantConversations solo tiene PK (Id) sin índice por OwnerUserId y barre también
        // PlatformAssistantMessages en el lote de 100 filas; se retira al indexar por OwnerUserId y acotar la lectura de mensajes.
        ["GET /api/platform/assistant/conversations"] = ["platform.\"PlatformAssistantConversations\"", "platform.\"PlatformAssistantMessages\""],
        // KAN-845 / KAN-852: ListTakenCountsAsync agrupa PlatformWhatsAppChats por AssigneeUserId IS NOT NULL y solo existe el
        // índice parcial opuesto (AssigneeUserId IS NULL); se retira al indexar AssigneeUserId WHERE AssigneeUserId IS NOT NULL.
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/people"] = ["platform.\"PlatformWhatsAppChats\""],
    };

    /// <summary>
    /// Las tablas de la lista que el plan <paramref name="planJson"/> (<c>EXPLAIN (FORMAT JSON, VERBOSE)</c>) lee enteras, en la
    /// forma <c>esquema."Tabla"</c>: un <c>Seq Scan</c>, un índice recorrido sin condición, o uno cuya única condición es la
    /// organización (la de RLS) y que después filtra por igualdad solo columnas que ningún índice de <paramref name="indexed"/>
    /// sirve. Con pocas filas PostgreSQL toma cualquier índice que empiece por <c>TenantId</c>; por eso la última regla mira el
    /// catálogo y no el índice elegido. Un <c>EXISTS</c> correlacionado puede salir con una tabla hash o fila por fila según las
    /// estadísticas, y las dos variantes dan el mismo veredicto: la clave de la tabla hash cuenta como la igualdad que la otra
    /// pone en el filtro, y la comparación con la tabla hash no cuenta (KAN-852).
    /// </summary>
    internal static string[] FullReads(string planJson, IReadOnlySet<string> growingTables,
        IReadOnlyDictionary<string, HashSet<string>> indexed)
    {
        using var plan = JsonDocument.Parse(planJson);
        var hashed = HashedSubPlanPattern().Matches(planJson).Select(match => match.Groups["name"].Value).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Nodes(plan.RootElement[0].GetProperty("Plan"), hashed, [])
                .Where(scan => scan.Node.TryGetProperty("Relation Name", out _))
                .Select(scan => (scan.Node, scan.Keys, Table: TableOf(scan.Node)))
                .Where(scan => growingTables.Contains(scan.Table)
                    && ReadsEverything(scan.Node, scan.Keys, indexed.GetValueOrDefault(scan.Table)))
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

    private static bool ReadsEverything(JsonElement node, string[] keys, HashSet<string>? indexed) =>
        node.GetProperty("Node Type").GetString() switch
        {
            "Seq Scan" => true,
            "Index Scan" or "Index Only Scan" => !node.TryGetProperty("Index Cond", out var condition)
                || OnlyTheOrganization(condition) && FiltersAnUnindexedColumn(node, keys, indexed),
            "Bitmap Heap Scan" => node.TryGetProperty("Recheck Cond", out var recheck)
                && OnlyTheOrganization(recheck) && FiltersAnUnindexedColumn(node, keys, indexed),
            _ => false,
        };

    // La condición de RLS sola: «(a."TenantId" = …)», sin otra columna.
    private static bool OnlyTheOrganization(JsonElement condition) =>
        condition.GetString() is { } text
        && text.Contains("\"TenantId\" = ", StringComparison.Ordinal)
        && !text.Contains(" AND ", StringComparison.Ordinal)
        && !text.Contains(" OR ", StringComparison.Ordinal);

    private enum Coverage
    {
        None = 0,
        Unindexed = 1,
        Covered = 2,
    }

    private static readonly Lazy<Dictionary<string, Dictionary<string, string>>> ModelColumnTypes = new(LoadModelColumnTypes);

    // Evalúa la estructura booleana del filtro: en un AND basta una restricción común cubierta por índice; en un OR cada rama debe
    // quedar acotada por un índice. Un filtro sin igualdades acompaña a un índice de orden y no alerta. Una función o una conversión
    // que cambia la expresión indexada (como uuid::text) cuenta como igualdad sin índice simple, mientras que varchar::text conserva
    // la búsqueda. Las claves de una subconsulta hash actúan como conjunciones de nivel superior equivalentes al filtro correlacionado.
    private static bool FiltersAnUnindexedColumn(JsonElement node, string[] keys, HashSet<string>? indexed)
    {
        var text = node.TryGetProperty("Filter", out var filter) ? filter.GetString() ?? string.Empty : string.Empty;
        var alias = AliasOf(node);
        var columnTypes = ColumnTypesOf(node);
        var coverage = EvaluateCondition(text.AsSpan(), alias, columnTypes, indexed);
        foreach (var key in keys)
        {
            var keyCoverage = key.Length > 0 && indexed?.Contains(key) == true ? Coverage.Covered : Coverage.Unindexed;
            if (keyCoverage > coverage) coverage = keyCoverage;
        }

        return coverage == Coverage.Unindexed;
    }

    private static string? AliasOf(JsonElement node)
    {
        if (node.TryGetProperty("Alias", out var own) && own.GetString() is { Length: > 0 } alias) return alias;
        foreach (var property in new[] { "Index Cond", "Recheck Cond" })
        {
            if (node.TryGetProperty(property, out var condition) && condition.GetString() is { } text
                && TenantAliasPattern().Match(text) is { Success: true } match)
                return match.Groups["alias"].Value;
        }

        return null;
    }

    private static Coverage EvaluateCondition(ReadOnlySpan<char> raw, string? alias,
        Dictionary<string, string>? columnTypes, HashSet<string>? indexed)
    {
        var expr = TrimOuterGroup(raw);
        if (expr.IsEmpty) return Coverage.None;

        var orRanges = SplitAtTopLevel(expr, "OR");
        if (orRanges.Count > 1)
        {
            var allCovered = true;
            var anyEquality = false;
            foreach (var (start, length) in orRanges)
            {
                var branch = EvaluateCondition(expr.Slice(start, length), alias, columnTypes, indexed);
                if (branch != Coverage.Covered) allCovered = false;
                if (branch != Coverage.None) anyEquality = true;
            }

            return allCovered ? Coverage.Covered : anyEquality ? Coverage.Unindexed : Coverage.None;
        }

        var andRanges = SplitAtTopLevel(expr, "AND");
        if (andRanges.Count > 1)
        {
            var best = Coverage.None;
            foreach (var (start, length) in andRanges)
            {
                var branch = EvaluateCondition(expr.Slice(start, length), alias, columnTypes, indexed);
                if (branch > best) best = branch;
            }

            return best;
        }

        if (HasLeadingKeyword(expr, "NOT")) return Coverage.None;
        // En un filtro, estas dos formas solo aceptan filas donde el predicado interno es verdadero.
        // Volver a evaluar el predicado completo conserva los AND y OR dentro de los paréntesis.
        const string isTrue = " IS TRUE";
        if (expr.EndsWith(isTrue, StringComparison.OrdinalIgnoreCase))
            return EvaluateCondition(expr[..^isTrue.Length], alias, columnTypes, indexed);

        const string coalesce = "COALESCE";
        if (HasLeadingKeyword(expr, coalesce))
        {
            var call = expr[coalesce.Length..].TrimStart();
            if (call.StartsWith("(") && GroupSpansEntireExpression(call))
            {
                var arguments = call[1..^1];
                var parts = SplitAtTopLevel(arguments, ",");
                if (parts.Count == 2 && arguments[parts[1].Start..].Trim().Equals("false", StringComparison.OrdinalIgnoreCase))
                    return EvaluateCondition(arguments[..parts[0].Length], alias, columnTypes, indexed);
            }
        }

        if (HasLeadingKeyword(expr, "ANY")) expr = TrimOuterGroup(expr[3..]);
        return EvaluateAtomicComparison(expr, alias, columnTypes, indexed);
    }

    private static Coverage EvaluateAtomicComparison(ReadOnlySpan<char> expr, string? alias,
        Dictionary<string, string>? columnTypes, HashSet<string>? indexed)
    {
        var eqPos = FindRootEquality(expr);
        if (eqPos < 0) return Coverage.None;
        var left = expr[..eqPos].Trim().ToString();
        var right = expr[(eqPos + 1)..].Trim().ToString();
        if (left.StartsWith("(hashed SubPlan ", StringComparison.Ordinal)
            || right.StartsWith("(hashed SubPlan ", StringComparison.Ordinal))
            return Coverage.None;
        var key = LookupKeyOf(left, alias, columnTypes) ?? LookupKeyOf(right, alias, columnTypes);
        if (key is null) return Coverage.None;
        return key.Length > 0 && indexed?.Contains(key) == true ? Coverage.Covered : Coverage.Unindexed;
    }

    private static ReadOnlySpan<char> TrimOuterGroup(ReadOnlySpan<char> raw)
    {
        var expr = raw.Trim();
        while (expr.Length >= 2 && expr[0] == '(' && expr[^1] == ')' && GroupSpansEntireExpression(expr))
            expr = expr[1..^1].Trim();
        return expr;
    }

    private static bool GroupSpansEntireExpression(ReadOnlySpan<char> expr)
    {
        var nesting = 0;
        var activeQuote = '\0';
        for (var pos = 0; pos < expr.Length; pos++)
        {
            var current = expr[pos];
            if (activeQuote != '\0')
            {
                if (current != activeQuote) continue;
                if (pos + 1 < expr.Length && expr[pos + 1] == activeQuote) pos++;
                else activeQuote = '\0';
                continue;
            }

            if (current is '\'' or '"') activeQuote = current;
            else if (current == '(') nesting++;
            else if (current == ')' && --nesting == 0) return pos == expr.Length - 1;
        }

        return false;
    }

    private static List<(int Start, int Length)> SplitAtTopLevel(ReadOnlySpan<char> expr, string separator)
    {
        var branches = new List<(int Start, int Length)>();
        var nesting = 0;
        var activeQuote = '\0';
        var branchStart = 0;
        for (var pos = 0; pos < expr.Length; pos++)
        {
            var current = expr[pos];
            if (activeQuote != '\0')
            {
                if (current != activeQuote) continue;
                if (pos + 1 < expr.Length && expr[pos + 1] == activeQuote) pos++;
                else activeQuote = '\0';
                continue;
            }

            if (current is '\'' or '"') activeQuote = current;
            else if (current == '(') nesting++;
            else if (current == ')') nesting--;
            else if (nesting == 0 && (separator == "," ? current == ',' : IsOperatorAt(expr, pos, separator)))
            {
                branches.Add((branchStart, pos - branchStart));
                pos += separator.Length - 1;
                branchStart = pos + 1;
            }
        }

        branches.Add((branchStart, expr.Length - branchStart));
        return branches;
    }

    private static bool IsOperatorAt(ReadOnlySpan<char> expr, int pos, string keyword) =>
        pos > 0
        && pos + keyword.Length < expr.Length
        && (char.IsWhiteSpace(expr[pos - 1]) || expr[pos - 1] == ')')
        && (char.IsWhiteSpace(expr[pos + keyword.Length]) || expr[pos + keyword.Length] == '(')
        && expr.Slice(pos, keyword.Length).Equals(keyword, StringComparison.OrdinalIgnoreCase);

    private static bool HasLeadingKeyword(ReadOnlySpan<char> expr, string keyword) =>
        expr.Length > keyword.Length
        && (char.IsWhiteSpace(expr[keyword.Length]) || expr[keyword.Length] == '(')
        && expr[..keyword.Length].Equals(keyword, StringComparison.OrdinalIgnoreCase);

    private static int FindRootEquality(ReadOnlySpan<char> expr)
    {
        var nesting = 0;
        var activeQuote = '\0';
        for (var pos = 0; pos < expr.Length; pos++)
        {
            var current = expr[pos];
            if (activeQuote != '\0')
            {
                if (current != activeQuote) continue;
                if (pos + 1 < expr.Length && expr[pos + 1] == activeQuote) pos++;
                else activeQuote = '\0';
                continue;
            }

            if (current is '\'' or '"') activeQuote = current;
            else if (current == '(') nesting++;
            else if (current == ')') nesting--;
            else if (nesting == 0 && current == '='
                && (pos == 0 || expr[pos - 1] is not ('!' or '<' or '>' or ':' or '='))
                && (pos + 1 == expr.Length || expr[pos + 1] is not ('=' or '>')))
                return pos;
        }

        return -1;
    }

    // Devuelve el nombre de la columna si la expresión es una columna simple sin conversión o con conversión compatible con el
    // índice btree (como varchar -> text), "" si aplica una función o un cast incompatible (como uuid -> text), o null si es ajena.
    private static string? LookupKeyOf(string expression, string? alias, Dictionary<string, string>? columnTypes)
    {
        var references = ColumnReferencePattern().Matches(expression)
            .Any(match => alias is null || match.Groups["alias"].Value == alias);
        if (!references) return null;
        if (BareColumnPattern().Match(expression) is not { Success: true } bare
            || alias is not null && bare.Groups["alias"].Value != alias)
            return string.Empty;
        var column = bare.Groups["column"].Value;
        var casts = bare.Groups["cast"].Captures;
        return PreservesBtreeLookup(columnTypes?.GetValueOrDefault(column), casts) ? column : string.Empty;
    }

    private static bool PreservesBtreeLookup(string? sourceType, CaptureCollection casts)
    {
        if (casts.Count == 0) return true;
        if (sourceType is null) return false;
        var current = sourceType;
        foreach (Capture capture in casts)
        {
            var target = CanonicalCastTarget(capture.Value.AsSpan(2).Trim());
            if (string.Equals(current, target, StringComparison.Ordinal)) continue;
            if (IsTextRelabelType(current) && IsTextRelabelType(target))
            {
                current = target;
                continue;
            }

            return false;
        }

        return true;
    }

    private static bool IsTextRelabelType(string type) =>
        type is "text" or "character varying";

    private static Dictionary<string, string>? ColumnTypesOf(JsonElement node) =>
        node.TryGetProperty("Relation Name", out var relation) && relation.GetString() is { } relationName
            ? ModelColumnTypes.Value.GetValueOrDefault(relationName)
            : null;

    private static Dictionary<string, Dictionary<string, string>> LoadModelColumnTypes()
    {
        var relations = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        foreach (var entityType in typeof(IGrowsWithoutBound).Assembly.GetTypes())
        {
            if (entityType.IsAbstract || !typeof(Entity).IsAssignableFrom(entityType)) continue;
            var columns = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var property in entityType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                MapPropertyColumns(property, columns);

            foreach (var relationName in CandidateRelationNames(entityType.Name))
                relations[relationName] = columns;
        }

        return relations;
    }

    private static void MapPropertyColumns(PropertyInfo property, Dictionary<string, string> columns)
    {
        var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (type == typeof(Money))
        {
            columns[property.Name + "Amount"] = "numeric";
            columns[property.Name + "Currency"] = "character";
        }
        else if (type == typeof(TaxId))
        {
            columns[property.Name + "TypeCode"] = "character varying";
            columns[property.Name + "Value"] = "character varying";
        }
        else if (MapScalarColumnType(type) is { } columnType)
        {
            columns[property.Name] = columnType;
            if (property.Name == "ManualTitle") columns["Title"] = columnType;
        }
    }

    private static string? MapScalarColumnType(Type type)
    {
        if (type == typeof(Guid)) return "uuid";
        if (type == typeof(string) || type.IsEnum) return "character varying";
        if (type == typeof(CurrencyCode)) return "character";
        if (type == typeof(bool)) return "boolean";
        if (type == typeof(int)) return "integer";
        if (type == typeof(long)) return "bigint";
        if (type == typeof(short)) return "smallint";
        if (type == typeof(uint)) return "xid";
        if (type == typeof(decimal)) return "numeric";
        if (type == typeof(double)) return "double precision";
        if (type == typeof(float)) return "real";
        if (type == typeof(DateTime)) return "timestamp with time zone";
        if (type == typeof(DateOnly)) return "date";
        if (type == typeof(TimeOnly)) return "time without time zone";
        if (type == typeof(byte[])) return "bytea";
        if (type == typeof(Guid[])) return "uuid[]";
        if (type == typeof(string[]) || typeof(IEnumerable<string>).IsAssignableFrom(type)) return "character varying[]";
        return typeof(ValueObject).IsAssignableFrom(type)
            && type.GetProperty("Value", BindingFlags.Public | BindingFlags.Instance)?.PropertyType == typeof(string)
            ? "character varying"
            : null;
    }

    private static string[] CandidateRelationNames(string entityName)
    {
        var plural = entityName.Length > 1 && entityName[^1] == 'y' && !"aeiouAEIOU".Contains(entityName[^2], StringComparison.Ordinal)
            ? entityName[..^1] + "ies"
            : entityName.EndsWith('s') || entityName.EndsWith("sh", StringComparison.Ordinal)
              || entityName.EndsWith("ch", StringComparison.Ordinal) || entityName.EndsWith('x') || entityName.EndsWith('z')
                ? entityName + "es"
                : entityName + "s";
        return [entityName, plural];
    }

    private static string CanonicalCastTarget(ReadOnlySpan<char> target)
    {
        var normalized = Regex.Replace(target.ToString().ToLowerInvariant(), @"\s+", " ");
        var isArray = normalized.EndsWith("[]", StringComparison.Ordinal);
        var core = isArray ? normalized[..^2].TrimEnd() : normalized;
        if (core.Contains('(', StringComparison.Ordinal)) return normalized;
        var canonical = CanonicalTypeAlias(core);
        return isArray ? canonical + "[]" : canonical;
    }

    private static string CanonicalTypeAlias(string type) =>
        type switch
        {
            "varchar" => "character varying",
            "char" or "bpchar" => "character",
            "int" or "int4" => "integer",
            "int2" => "smallint",
            "int8" => "bigint",
            "bool" => "boolean",
            "timestamptz" => "timestamp with time zone",
            _ => type,
        };

    // Cada nodo con las columnas propias (de su alias) por las que la subconsulta hash que lo contiene arma su tabla: la salida
    // de esa subconsulta. El texto del plan dice «hashed SubPlan N» donde la usa.
    private static IEnumerable<(JsonElement Node, string[] Keys)> Nodes(JsonElement node, HashSet<string> hashed, string[] outputs)
    {
        if (node.TryGetProperty("Subplan Name", out var name) && name.GetString() is { } subplan)
            outputs = hashed.Contains(subplan) && node.TryGetProperty("Output", out var output)
                ? [.. output.EnumerateArray().Select(column => column.GetString() ?? string.Empty)]
                : [];
        var alias = node.TryGetProperty("Alias", out var own) ? own.GetString() : null;
        var columnTypes = ColumnTypesOf(node);
        string[] keys = alias is null ? [] :
        [
            .. outputs.Select(column => LookupKeyOf(column, alias, columnTypes)).OfType<string>(),
        ];
        IEnumerable<(JsonElement, string[])> self = [(node, keys)];
        return node.TryGetProperty("Plans", out var children)
            ? self.Concat(children.EnumerateArray().SelectMany(child => Nodes(child, hashed, outputs)))
            : self;
    }

    [GeneratedRegex(@"hashed (?<name>SubPlan \d+)", RegexOptions.CultureInvariant)]
    private static partial Regex HashedSubPlanPattern();

    [GeneratedRegex(@"(?<alias>\w+)\.""TenantId""", RegexOptions.CultureInvariant)]
    private static partial Regex TenantAliasPattern();

    [GeneratedRegex(@"(?<alias>\w+)\.""(?<column>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex ColumnReferencePattern();

    // Una columna sola (con paréntesis o casts de tipo de PostgreSQL), sin funciones ni operadores que la envuelvan.
    [GeneratedRegex(@"^\(*(?<alias>\w+)\.""(?<column>[^""]+)""(?:\)*(?<cast>::[\w ]+(?:\(\d+(?:,\s*\d+)*\))?(?:\[\])?))*\)*$",
        RegexOptions.CultureInvariant)]
    private static partial Regex BareColumnPattern();
}
