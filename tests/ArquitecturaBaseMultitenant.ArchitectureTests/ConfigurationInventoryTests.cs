using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// El inventario de configuración (<c>docs/despliegue/configuracion.json</c>) es la fuente de la referencia de la web y de
/// las páginas de despliegue: tiene que nombrar cada clave que el código lee, y nada que el código ya no lea. Las claves
/// salen de las clases de opciones con su constante <c>SectionName</c> o <c>Section</c> (por reflexión, propiedad por
/// propiedad), de los interruptores de módulo, de los literales de <c>configuration["…"]</c>, <c>GetConnectionString</c>,
/// <c>GetSection</c>, <c>GetValue</c>, <c>AddParameter</c> y <c>GetEnvironmentVariable</c> en <c>src/</c>, de los
/// <c>appsettings*.json</c> y de las variables <c>import.meta.env.VITE_*</c> del front.
/// </summary>
public sealed partial class ConfigurationInventoryTests
{
    private const string Placeholder = "<clave>";
    private const string FrontGroup = "Front";
    private static readonly string Root = SolutionRoot.FullPath;
    private static readonly string SourceRoot = Path.Combine(Root, "src");
    private static readonly string InventoryPath = Path.Combine(Root, "docs", "despliegue", "configuracion.json");
    private static readonly string FrontRoot = Path.GetFullPath(Path.Combine(Root, "..", "ArquitecturaBaseMutitenantFront"));

    private static readonly Assembly[] BackendAssemblies =
    [
        Assembly.Load("ArquitecturaBaseMultitenant.Application"),
        Assembly.Load("ArquitecturaBaseMultitenant.Infrastructure"),
        Assembly.Load("ArquitecturaBaseMultitenant.Api"),
    ];

    /// <summary>Secciones enlazadas con un literal en lugar de una constante de la clase de opciones.</summary>
    private static readonly Dictionary<string, string> LiteralBindings = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Files"] = "ArquitecturaBaseMultitenant.Infrastructure.Files.LocalFileStoreOptions",
    };

    /// <summary>Claves que existen pero cuyo nombre se arma en tiempo de ejecución, o que lee el host y no el proyecto.</summary>
    private static readonly (string Key, string Reason)[] DynamicKeys =
    [
        ("Authentication:Certificates:Signing:Base64", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("Authentication:Certificates:Signing:Path", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("Authentication:Certificates:Signing:Password", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("Authentication:Certificates:Encryption:Base64", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("Authentication:Certificates:Encryption:Path", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("Authentication:Certificates:Encryption:Password", "CertificateLoader arma la ruta con el propósito del certificado"),
        ("ASPNETCORE_ENVIRONMENT", "la lee el host de ASP.NET Core, no el código del proyecto"),
    ];

    /// <summary>Lecturas con un nombre que este test no resuelve; cada una dice por qué igual quedan cubiertas.</summary>
    private static readonly (string File, string Expression, string Reason)[] DynamicReads =
    [
        ("FeatureEmergencySwitch.cs", "$\"FeatureManagement:{key}\"", "las claves salen de los IFeatureDefinitionContributor, que este test recorre"),
        ("QueuesRegistration.cs", "sectionName", "lee QueueOptions y DatabasePoolOptions, que se recorren por su SectionName"),
    ];

    [Fact]
    public void Inventory_rows_are_complete_unique_and_ordered()
    {
        var rows = ReadInventory();
        var problems = new List<string>();

        foreach (var row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.Key) || string.IsNullOrWhiteSpace(row.Group) || string.IsNullOrWhiteSpace(row.Description))
                problems.Add($"«{row.Key}»: le falta clave, grupo o descripción.");
            if (row.State is not ("existe" or "planeada"))
                problems.Add($"«{row.Key}»: el estado tiene que ser «existe» o «planeada», no «{row.State}».");
            if (row.State == "planeada" && string.IsNullOrWhiteSpace(row.Task))
                problems.Add($"«{row.Key}»: una fila «planeada» dice en «tarea» qué tarea del plan la trae (por ejemplo B11).");
            if (row.Key.Contains("__", StringComparison.Ordinal))
                problems.Add($"«{row.Key}»: la clave va con «:»; la forma con «__» la calcula la web.");
        }

        problems.AddRange(rows.GroupBy(row => row.Key, StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1)
            .Select(group => $"«{group.Key}» está {group.Count()} veces: dejá una sola fila."));

        var ordered = rows.OrderBy(row => row.Group, StringComparer.Ordinal).ThenBy(row => row.Key, StringComparer.Ordinal).ToList();
        var firstOutOfPlace = rows.Select((row, index) => (row, index)).FirstOrDefault(pair => !ReferenceEquals(pair.row, ordered[pair.index]));
        if (firstOutOfPlace.row is not null)
            problems.Add($"Las filas van ordenadas por «grupo» y después por «clave» (orden ordinal): «{firstOutOfPlace.row.Key}» está fuera de lugar; en su lugar va «{ordered[firstOutOfPlace.index].Key}».");

        Assert.True(problems.Count == 0, Report("El inventario docs/despliegue/configuracion.json está mal formado:", problems));
    }

    [Fact]
    public void Every_key_the_backend_reads_is_in_the_inventory()
    {
        var rows = ReadInventory().ToDictionary(row => row.Key, StringComparer.OrdinalIgnoreCase);
        var read = BackendKeys();

        var missing = read.Where(pair => !rows.ContainsKey(pair.Key))
            .Select(pair => $"{pair.Key} (la lee {pair.Value})").Order(StringComparer.Ordinal).ToList();
        Assert.True(missing.Count == 0, Report(
            "El código lee estas claves y docs/despliegue/configuracion.json no las tiene. Agregá una fila por clave, con su grupo, " +
            "descripción, valor por defecto y \"estado\": \"existe\":", missing));

        var planned = read.Keys.Where(key => rows[key].State == "planeada").Order(StringComparer.Ordinal).ToList();
        Assert.True(planned.Count == 0, Report(
            "Estas filas dicen «planeada», pero el código ya las lee: pasalas a \"estado\": \"existe\" y dejá \"tarea\": null:", planned));
    }

    [Fact]
    public void Every_section_the_backend_reads_has_keys_in_the_inventory()
    {
        var keys = ReadInventory().Select(row => row.Key).ToList();
        var empty = SourceReads().Sections
            .Where(section => !keys.Any(key => key.StartsWith(section + ":", StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.Ordinal).ToList();

        Assert.True(empty.Count == 0, Report(
            "El código lee estas secciones con GetSection y el inventario no tiene ninguna clave adentro. Agregá sus claves hoja:", empty));
    }

    [Fact]
    public void Every_existing_row_is_read_by_the_code()
    {
        var known = new HashSet<string>(BackendKeys().Keys, StringComparer.OrdinalIgnoreCase);
        known.UnionWith(DynamicKeys.Select(entry => entry.Key));
        var frontAvailable = Directory.Exists(FrontRoot);
        if (frontAvailable) known.UnionWith(FrontKeys().Keys);

        var stale = ReadInventory()
            .Where(row => row.State == "existe" && !known.Contains(row.Key) && (frontAvailable || row.Group != FrontGroup))
            .Select(row => row.Key).ToList();

        Assert.True(stale.Count == 0, Report(
            "Estas filas dicen «existe», pero el código no las lee. Borralas, marcalas \"estado\": \"planeada\" con su \"tarea\" " +
            "o, si el código arma el nombre en tiempo de ejecución, sumalas a DynamicKeys de ConfigurationInventoryTests con el motivo:", stale));
    }

    [Fact]
    public void Every_Vite_variable_the_front_reads_is_in_the_inventory()
    {
        Assert.SkipUnless(Directory.Exists(FrontRoot),
            $"No está el front en {FrontRoot}: se salta la comparación de las variables VITE_* (el resto del inventario sí se comprueba).");

        var rows = ReadInventory().ToDictionary(row => row.Key, StringComparer.OrdinalIgnoreCase);
        var problems = FrontKeys()
            .Where(pair => !rows.TryGetValue(pair.Key, out var row) || row.Group != FrontGroup || row.State != "existe")
            .Select(pair => $"{pair.Key} (la lee {pair.Value})").Order(StringComparer.Ordinal).ToList();

        Assert.True(problems.Count == 0, Report(
            $"El front lee estas variables y el inventario no las tiene como \"grupo\": \"{FrontGroup}\" y \"estado\": \"existe\". Agregá su fila:", problems));
    }

    [Fact]
    public void Configuration_reads_use_names_the_inventory_test_can_resolve()
    {
        var reads = SourceReads();
        var unresolved = reads.Unresolved
            .Where(read => !DynamicReads.Any(entry => entry.File == read.File && entry.Expression == read.Expression))
            .Select(read => $"{read.File}: {read.Expression}").ToList();
        var literalBindings = reads.LiteralBindings.Where(section => !LiteralBindings.ContainsKey(section))
            .Select(section => $"BindConfiguration(\"{section}\")").ToList();

        Assert.True(unresolved.Count == 0, Report(
            "El código lee la configuración con un nombre que ConfigurationInventoryTests no puede resolver. Usá un literal o una " +
            "constante string, o sumá la lectura a DynamicReads con el motivo por el que igual queda en el inventario:", unresolved));
        Assert.True(literalBindings.Count == 0, Report(
            "Estas secciones se enlazan con un literal: poné una constante SectionName en la clase de opciones o sumala a " +
            "LiteralBindings de ConfigurationInventoryTests:", literalBindings));
    }

    [Fact]
    public void Source_scan_resolves_literals_constants_and_interpolations()
    {
        const string source = """
            private const string GoogleSection = "Authentication:Google";
            var id = configuration[GoogleSection + ":ClientId"];
            var delivery = configuration[$"{EmailOptions.SectionName}:Delivery"];
            var issuer = app.Configuration["Authentication:Issuer"];
            var flag = configuration[$"FeatureManagement:{key}"];
            var db = configuration.GetConnectionString("appdb");
            services.AddOptions<HostOptions>().Configure<IConfiguration>((options, root) => root.GetSection("HostOptions").Bind(options));
            var password = builder.AddParameter("postgres-password", secret: true);
            var e2e = Environment.GetEnvironmentVariable("MT_E2E_ISOLATED");
            services.AddOptions<X>().BindConfiguration("Files");
            """;
        var types = new Dictionary<string, string>(StringComparer.Ordinal) { ["EmailOptions.SectionName"] = "Email" };

        var reads = ScanSource("Probe.cs", source, types);

        Assert.Equal(
            new[] { "Authentication:Google:ClientId", "Authentication:Issuer", "ConnectionStrings:appdb", "Email:Delivery", "MT_E2E_ISOLATED", "postgres-password" },
            reads.Keys.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new[] { "HostOptions" }, reads.Sections);
        Assert.Equal(new[] { "Files" }, reads.LiteralBindings);
        Assert.Equal(new[] { ("Probe.cs", "$\"FeatureManagement:{key}\"") }, reads.Unresolved);
    }

    private static List<InventoryRow> ReadInventory()
    {
        Assert.True(File.Exists(InventoryPath), $"Falta {InventoryPath}: es el inventario de configuración que arma la referencia de la web.");
        using var document = JsonDocument.Parse(File.ReadAllText(InventoryPath));
        Assert.True(document.RootElement.TryGetProperty("claves", out var keys) && keys.ValueKind == JsonValueKind.Array,
            "docs/despliegue/configuracion.json tiene que ser un objeto con un arreglo «claves».");

        return keys.EnumerateArray().Select(row => new InventoryRow(
            Text(row, "clave") ?? string.Empty,
            Text(row, "grupo") ?? string.Empty,
            Text(row, "descripcion") ?? string.Empty,
            Text(row, "estado") ?? string.Empty,
            Text(row, "tarea"))).ToList();
    }

    private static string? Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>Cada clave que lee el back, con quién la lee.</summary>
    private static Dictionary<string, string> BackendKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, origin) in OptionKeys().Concat(FeatureKeys()).Concat(SourceReads().Keys.Select(pair => (pair.Key, pair.Value)))
            .Concat(SettingsFileKeys()))
            keys.TryAdd(key, origin);
        return keys;
    }

    private static IEnumerable<(string Key, string Origin)> OptionKeys()
    {
        var types = BackendAssemblies.SelectMany(assembly => assembly.GetTypes()).ToList();
        foreach (var type in types)
        {
            var section = type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .FirstOrDefault(field => field is { IsLiteral: true, Name: "SectionName" or "Section" } && field.FieldType == typeof(string))
                ?.GetRawConstantValue() as string;
            if (section is null) continue;

            // Una clase estática declara la sección y la enlaza con su tipo anidado (ForwardedHeadersExtensions).
            var targets = type is { IsAbstract: true, IsSealed: true }
                ? type.GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Where(nested => Leaves(section, nested, 0).Any())
                : new[] { type };
            foreach (var target in targets)
                foreach (var key in Leaves(section, target, 0))
                    yield return (key, target.FullName ?? target.Name);
        }

        foreach (var (section, typeName) in LiteralBindings)
        {
            var type = types.SingleOrDefault(candidate => candidate.FullName == typeName);
            Assert.True(type is not null, $"LiteralBindings nombra {typeName}, que ya no existe: actualizá la tabla.");
            foreach (var key in Leaves(section, type, 0)) yield return (key, typeName);
        }
    }

    private static IEnumerable<string> Leaves(string prefix, Type type, int depth)
    {
        Assert.True(depth < 6, $"Las opciones de {prefix} se anidan demasiado: revisá si una propiedad se refiere a su propio tipo.");
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.GetIndexParameters().Length > 0 || property.GetMethod is not { IsPublic: true }) continue;
            // El binder llena las propiedades con set o init públicos y también las colecciones de solo lectura.
            if (property.SetMethod is not { IsPublic: true } && !IsCollection(property.PropertyType)) continue;
            foreach (var leaf in LeavesOf(prefix + ":" + property.Name, property.PropertyType, depth)) yield return leaf;
        }
    }

    private static IEnumerable<string> LeavesOf(string key, Type type, int depth)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (IsScalar(underlying)) return [key];
        if (GenericArgument(underlying, typeof(IDictionary<,>), 1) is { } value) return LeavesOf(key + ":" + Placeholder, value, depth + 1);
        if (ElementType(underlying) is { } element) return IsScalar(Nullable.GetUnderlyingType(element) ?? element) ? [key] : LeavesOf(key + ":" + Placeholder, element, depth + 1);
        return Leaves(key, underlying, depth + 1);
    }

    private static bool IsScalar(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(TimeSpan)
        || type == typeof(DateTime) || type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly)
        || type == typeof(Guid) || type == typeof(Uri);

    private static bool IsCollection(Type type) =>
        type != typeof(string) && (GenericArgument(type, typeof(IDictionary<,>), 1) is not null || ElementType(type) is not null);

    private static Type? ElementType(Type type) =>
        type.IsArray ? type.GetElementType() : type == typeof(string) ? null : GenericArgument(type, typeof(IEnumerable<>), 0);

    private static Type? GenericArgument(Type type, Type definition, int position) =>
        type.GetInterfaces().Append(type)
            .FirstOrDefault(candidate => candidate.IsGenericType && candidate.GetGenericTypeDefinition() == definition)
            ?.GetGenericArguments()[position];

    /// <summary>El interruptor de emergencia de cada módulo: <c>FeatureManagement:&lt;clave&gt;</c>.</summary>
    private static IEnumerable<(string Key, string Origin)> FeatureKeys() =>
        BackendAssemblies.SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsAbstract: false, IsInterface: false } && typeof(IFeatureDefinitionContributor).IsAssignableFrom(type))
            .SelectMany(type => ((IFeatureDefinitionContributor)Activator.CreateInstance(type, nonPublic: true)!).Definitions
                .Select(definition => ("FeatureManagement:" + definition.Key, type.FullName ?? type.Name)));

    private static IEnumerable<(string Key, string Origin)> SettingsFileKeys() =>
        SourceFiles("appsettings*.json").SelectMany(path =>
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            return Flatten(null, document.RootElement).Select(key => (key, Path.GetRelativePath(Root, path))).ToList();
        });

    private static IEnumerable<string> Flatten(string? prefix, JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Object => element.EnumerateObject()
            .SelectMany(property => Flatten(prefix is null ? property.Name : prefix + ":" + property.Name, property.Value)),
        JsonValueKind.Array when element.EnumerateArray().Any(item => item.ValueKind is JsonValueKind.Object or JsonValueKind.Array) =>
            element.EnumerateArray().SelectMany(item => Flatten(prefix + ":" + Placeholder, item)).Distinct(StringComparer.Ordinal),
        _ => prefix is null ? [] : [prefix],
    };

    private static Dictionary<string, string> FrontKeys()
    {
        var keys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(Path.Combine(FrontRoot, "src"), "*.*", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".ts", StringComparison.Ordinal) || path.EndsWith(".tsx", StringComparison.Ordinal)))
            foreach (Match match in ViteVariable().Matches(File.ReadAllText(path)))
                keys.TryAdd(match.Groups["name"].Value, Path.GetRelativePath(FrontRoot, path));
        return keys;
    }

    private static SourceScan SourceReads()
    {
        var typeConstants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var type in BackendAssemblies.SelectMany(assembly => assembly.GetTypes()))
            foreach (var field in type.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)
                .Where(field => field.IsLiteral && field.FieldType == typeof(string)))
                typeConstants.TryAdd(type.Name + "." + field.Name, (string)field.GetRawConstantValue()!);

        var total = new SourceScan(new(StringComparer.OrdinalIgnoreCase), [], [], []);
        foreach (var path in SourceFiles("*.cs"))
        {
            var scan = ScanSource(Path.GetFileName(path), File.ReadAllText(path), typeConstants);
            foreach (var (key, _) in scan.Keys) total.Keys.TryAdd(key, Path.GetRelativePath(Root, path));
            total.Sections.AddRange(scan.Sections.Except(total.Sections, StringComparer.OrdinalIgnoreCase));
            total.LiteralBindings.AddRange(scan.LiteralBindings.Except(total.LiteralBindings, StringComparer.OrdinalIgnoreCase));
            total.Unresolved.AddRange(scan.Unresolved);
        }
        return total;
    }

    private static SourceScan ScanSource(string file, string source, IReadOnlyDictionary<string, string> typeConstants)
    {
        var fileConstants = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in StringConstant().Matches(source))
            fileConstants.TryAdd(match.Groups["name"].Value, match.Groups["value"].Value);

        var scan = new SourceScan(new(StringComparer.OrdinalIgnoreCase), [], [], []);
        // «root» es una configuración solo donde el archivo la recibe como IConfiguration; si no, es un nodo JSON o un texto.
        var rootIsConfiguration = source.Contains("IConfiguration", StringComparison.Ordinal);
        foreach (Match match in ConfigurationIndexer().Matches(source))
        {
            if (match.Groups["receiver"].Value == "root" && !rootIsConfiguration) continue;
            var expression = match.Groups["expression"].Value.Trim();
            if (Resolve(expression, fileConstants, typeConstants) is { } key) scan.Keys.TryAdd(key, file);
            else scan.Unresolved.Add((file, expression));
        }
        foreach (Match match in ConfigurationSection().Matches(source))
        {
            if (match.Groups["receiver"].Value == "root" && !rootIsConfiguration) continue;
            var expression = match.Groups["expression"].Value.Trim();
            if (Resolve(expression, fileConstants, typeConstants) is { } section) scan.Sections.Add(section);
            else scan.Unresolved.Add((file, expression));
        }
        foreach (Match match in LiteralRead().Matches(source))
        {
            var name = match.Groups["name"].Value;
            scan.Keys.TryAdd(match.Groups["method"].Value == "GetConnectionString" ? "ConnectionStrings:" + name : name, file);
        }
        foreach (Match match in LiteralBinding().Matches(source)) scan.LiteralBindings.Add(match.Groups["name"].Value);
        return scan;
    }

    /// <summary>Resuelve un literal, una constante del archivo, <c>Tipo.Constante</c>, una suma de esos o una interpolación.</summary>
    private static string? Resolve(string expression, IReadOnlyDictionary<string, string> fileConstants,
        IReadOnlyDictionary<string, string> typeConstants)
    {
        var parts = new List<string>();
        foreach (var token in expression.Split('+').Select(part => part.Trim()))
        {
            string? value;
            if (token.StartsWith("$\"", StringComparison.Ordinal) && token.EndsWith('"'))
            {
                var unresolved = false;
                value = InterpolationHole().Replace(token[2..^1], hole =>
                {
                    var resolved = ResolveName(hole.Groups["name"].Value.Trim(), fileConstants, typeConstants);
                    unresolved |= resolved is null;
                    return resolved ?? string.Empty;
                });
                if (unresolved) return null;
            }
            else if (token.Length >= 2 && token.StartsWith('"') && token.EndsWith('"'))
            {
                value = token[1..^1];
            }
            else
            {
                value = ResolveName(token, fileConstants, typeConstants);
            }

            if (value is null) return null;
            parts.Add(value);
        }
        return string.Concat(parts);
    }

    private static string? ResolveName(string name, IReadOnlyDictionary<string, string> fileConstants,
        IReadOnlyDictionary<string, string> typeConstants)
    {
        var nameOf = NameOf().Match(name);
        if (nameOf.Success) return nameOf.Groups["member"].Value;
        if (fileConstants.TryGetValue(name, out var local)) return local;
        var segments = name.Split('.');
        return segments.Length >= 2 && typeConstants.TryGetValue(segments[^2] + "." + segments[^1], out var qualified) ? qualified : null;
    }

    private static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(SourceRoot, pattern, SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => segment is "bin" or "obj" or "Migrations"));

    private static string Report(string title, IEnumerable<string> lines) =>
        title + Environment.NewLine + string.Join(Environment.NewLine, lines.Select(line => "- " + line));

    [GeneratedRegex(@"\b(?:\w+\.)?(?<receiver>\w*[cC]onfiguration|root)\s*\[(?<expression>[^\[\]]+)\]", RegexOptions.CultureInvariant)]
    private static partial Regex ConfigurationIndexer();

    [GeneratedRegex(@"\b(?:\w+\.)?(?<receiver>\w*[cC]onfiguration|root)\s*\.GetSection\((?<expression>[^()]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex ConfigurationSection();

    [GeneratedRegex(@"\b(?<method>GetConnectionString|AddParameter|GetEnvironmentVariable|GetValue<[^>]+>)\(\s*""(?<name>[^""]+)""", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralRead();

    [GeneratedRegex(@"\bBindConfiguration\(\s*""(?<name>[^""]+)""\s*\)", RegexOptions.CultureInvariant)]
    private static partial Regex LiteralBinding();

    [GeneratedRegex(@"\bconst\s+string\s+(?<name>\w+)\s*=\s*""(?<value>[^""]*)""\s*;", RegexOptions.CultureInvariant)]
    private static partial Regex StringConstant();

    [GeneratedRegex(@"\{(?<name>[^{}]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex InterpolationHole();

    [GeneratedRegex(@"^nameof\(\s*(?:[\w.]+\.)?(?<member>\w+)\s*\)$", RegexOptions.CultureInvariant)]
    private static partial Regex NameOf();

    [GeneratedRegex(@"import\.meta\.env\.(?<name>VITE_\w+)", RegexOptions.CultureInvariant)]
    private static partial Regex ViteVariable();

    private sealed record InventoryRow(string Key, string Group, string Description, string State, string? Task);

    private sealed record SourceScan(
        Dictionary<string, string> Keys,
        List<string> Sections,
        List<string> LiteralBindings,
        List<(string File, string Expression)> Unresolved);
}
