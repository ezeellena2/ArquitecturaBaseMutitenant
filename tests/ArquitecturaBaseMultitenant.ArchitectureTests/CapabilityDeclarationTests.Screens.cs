using System.Globalization;
using System.Resources;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Control de las pantallas declaradas para el ícono del Asistente (Base común de IA, A3): cada ruta privada de
/// <c>frontend-routes.json</c>, en cada acceso que la usa, corresponde a una pantalla declarada o a la lista explícita sin
/// ícono con su motivo; cada <c>Record</c> nombra una lectura existente, sin otros parámetros obligatorios y compatible con
/// los permisos de la pantalla; toda lectura, reporte o acción con <c>Screen</c> nombra una pantalla declarada; y cada
/// pantalla tiene textos en español e inglés.
/// </summary>
public sealed partial class CapabilityDeclarationTests
{
    private static readonly CultureInfo SpanishCulture = CultureInfo.InvariantCulture;
    private static readonly CultureInfo EnglishCulture = CultureInfo.GetCultureInfo("en");

    /// <summary>
    /// Lista cerrada de rutas del front donde el ícono no aparece (spec-parte-icono.md#en-qué-pantallas-va), con su motivo.
    /// </summary>
    private static readonly Dictionary<string, string> NoIconRoutes = new(StringComparer.Ordinal)
    {
        ["/"] = "Portada pública e Inicio personal: sin sesión no hay Asistente, y en el Inicio el chat ya está ahí.",
        ["/org"] = "Inicio de Organización: el chat ya está ahí.",
        ["/plataforma"] = "Inicio de Plataforma: el chat ya está ahí.",
        ["/asistente"] = "Sección Asistente del teléfono en acceso Personal: el chat ya está ahí.",
        ["/org/asistente"] = "Sección Asistente del teléfono en acceso Empresa: el chat ya está ahí.",
        ["/plataforma/asistente"] = "Sección Asistente del teléfono en Plataforma: el chat ya está ahí.",
        ["/aceptar-terminos"] = "Aceptar términos: el Asistente exige los documentos legales aceptados.",
        ["/mensajes/asistente"] = "Permiso del Asistente por WhatsApp desde Personal: se decide ahí si el Asistente puede contestar, y el aviso ya lo explica.",
        ["/org/asistente/whatsapp"] = "Permiso del Asistente por WhatsApp desde Empresa: se decide ahí si el Asistente puede contestar, y el aviso ya lo explica.",
        ["/login"] = "Ingreso personal: no hay sesión.",
        ["/login/empresa"] = "Ingreso de empresa: no hay sesión.",
        ["/registro"] = "Registro personal: no hay sesión.",
        ["/registro/empresa"] = "Registro de empresa: no hay sesión.",
        ["/invitacion"] = "Aceptación de invitación: no hay sesión.",
        ["/recuperar"] = "Recuperación de cuenta: no hay sesión.",
        ["/empresas"] = "Directorio público de organizaciones: página pública sin sesión.",
        ["/terminos"] = "Términos y condiciones: página pública sin sesión.",
        ["/privacidad"] = "Política de privacidad: página pública sin sesión.",
        ["/auth/callback"] = "Callback de autenticación OIDC: protocolo sin pantalla de usuario.",
        ["/silent-renew.html"] = "Renovación silenciosa OIDC: página técnica sin interfaz.",
    };

    /// <summary>Rutas compartidas en el router entre acceso Personal y Empresa (ambos deben declarar su pantalla).</summary>
    private static readonly Dictionary<string, Access[]> SharedPrivateRoutes = new(StringComparer.Ordinal)
    {
        ["/cuenta"] = [Access.Consumer, Access.Business],
        ["/avisos"] = [Access.Consumer, Access.Business],
        ["/mas"] = [Access.Consumer, Access.Business],
    };

    [Fact]
    public void Every_private_frontend_route_has_a_declared_screen_or_explicit_no_icon_reason()
    {
        var entries = DeclaredScreens();
        Assert.NotEmpty(entries);
        var routes = LoadFrontendInventory();
        Assert.Empty(FrontendRouteScreenViolations(routes, entries));
    }

    [Fact]
    public void Every_declared_screen_has_unique_key_valid_record_and_bilingual_texts()
    {
        var entries = DeclaredScreens();
        var reads = DeclaredReads();
        Assert.NotEmpty(entries);
        Assert.Empty(ScreenDefinitionViolations(entries, reads));
    }

    [Fact]
    public void Every_capability_and_action_screen_reference_exists_in_declared_screens()
    {
        var known = DeclaredScreens().Select(entry => entry.Screen.Key).ToHashSet(StringComparer.Ordinal);
        var violations = new List<string>();

        foreach (var read in DeclaredReads())
            if (read.Screen is { } screen)
                foreach (var (_, key) in screen.Entries())
                    if (!known.Contains(key))
                        violations.Add($"Lectura {read.Key}@{read.Version}: la pantalla '{key}' no está declarada en ningún *ScreenSource.");

        foreach (var dataset in DeclaredDatasets())
            if (dataset.Screen is { } screen)
                foreach (var (_, key) in screen.Entries())
                    if (!known.Contains(key))
                        violations.Add($"Dataset {dataset.Id}: la pantalla '{key}' no está declarada en ningún *ScreenSource.");

        foreach (var action in DeclaredActions())
            if (!known.Contains(action.Screen))
                violations.Add($"Acción {action.Key}: la pantalla '{action.Screen}' no está declarada en ningún *ScreenSource.");

        Assert.Empty(violations);
    }

    /// <summary>Un «Ver…» a una pantalla con identificador solo se arma si la consulta llevó ese identificador.</summary>
    [Fact]
    public void No_read_or_report_points_to_a_screen_with_an_identifier_it_does_not_have()
    {
        var screens = DeclaredScreens().Select(entry => entry.Screen).ToDictionary(screen => screen.Key, StringComparer.Ordinal);
        var declared = DeclaredReads().SelectMany(read => Targets($"Lectura {read.Key}@{read.Version}", read.Screen,
                read.Parameters.Select(parameter => parameter.Name)))
            .Concat(DeclaredDatasets().SelectMany(dataset => Targets($"Dataset {dataset.Id}", dataset.Screen, [])));

        Assert.Empty(UnreachableScreenViolations(declared, screens));
    }

    [Fact]
    public void Detector_rejects_a_read_that_points_to_an_identifier_it_does_not_have()
    {
        var screens = new Dictionary<string, AssistantScreen>(StringComparer.Ordinal)
        {
            ["business.probe.detail"] = new("business.probe.detail", Access.Business, "/org/probe/{parentId}/items/{id}")
            {
                Record = new("probe", "org_probe", 1, "itemId", "probeId"),
            },
            ["business.probe.unrecorded"] = new("business.probe.unrecorded", Access.Business, "/org/probe/{id}"),
        };

        var violations = UnreachableScreenViolations(
        [
            ("completa", "business.probe.detail", ["probeId", "itemId"]),
            ("sin registro", "business.probe.detail", ["probeId"]),
            ("sin principal", "business.probe.detail", ["itemId"]),
            ("sin declarar", "business.probe.unrecorded", ["id"]),
        ], screens).ToArray();

        Assert.Equal(3, violations.Length);
        Assert.DoesNotContain(violations, violation => violation.StartsWith("completa", StringComparison.Ordinal));
    }

    private static IEnumerable<(string Source, string Screen, IReadOnlyCollection<string> Parameters)> Targets(string source,
        CapabilityScreen? screen, IEnumerable<string> parameters)
    {
        string[] names = [.. parameters];
        return screen is null ? [] : screen.Entries().Select(entry => (source, entry.Key, (IReadOnlyCollection<string>)names));
    }

    private static IEnumerable<string> UnreachableScreenViolations(
        IEnumerable<(string Source, string Screen, IReadOnlyCollection<string> Parameters)> declared,
        Dictionary<string, AssistantScreen> screens)
    {
        foreach (var (source, key, parameters) in declared)
        {
            if (!screens.TryGetValue(key, out var screen)) continue;
            var missingId = screen.Route.Contains("{id}", StringComparison.Ordinal)
                && (screen.Record is not { } record || !parameters.Contains(record.Parameter));
            var missingParent = screen.Route.Contains("{parentId}", StringComparison.Ordinal)
                && (screen.Record?.ParentParameter is not { } parent || !parameters.Contains(parent));
            if (missingId || missingParent)
                yield return $"{source}: la pantalla '{key}' ({screen.Route}) pide un identificador que no tiene.";
        }
    }

    [Fact]
    public void Detector_rejects_missing_screen_bad_record_and_missing_screen_texts()
    {
        var missingRouteViolations = FrontendRouteScreenViolations(
            [new("/org/nueva-pantalla", [Access.Business])], []).ToArray();
        Assert.Contains(missingRouteViolations, v => v.Contains("/org/nueva-pantalla", StringComparison.Ordinal));

        var read = new ReadCapability("org_probe", 1, Access.Business, [Permissions.Roles.Read], null,
            [new("id", "uuid", true), new("extraRequired", "string", true)])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = null,
        };
        var emptyResources = new ResourceManager("NonExistent.Resources", typeof(CapabilityDeclarationTests).Assembly);
        var badScreen = new AssistantScreen("business.probe", Access.Business, "/org/probe/{id}")
        {
            Permissions = [Permissions.Users.Read],
            Record = new("probe", "org_probe", 1, "id"),
        };
        var missingReadScreen = new AssistantScreen("business.probe.missing", Access.Business, "/org/probe/missing/{id}")
        {
            Permissions = [Permissions.Roles.Read],
            Record = new("probe", "org_missing_read", 1, "id"),
        };

        var violations = ScreenDefinitionViolations(
            [(badScreen, emptyResources), (missingReadScreen, emptyResources)],
            [read]).ToArray();

        Assert.Contains(violations, v => v.Contains("extraRequired", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("permiso", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(violations, v => v.Contains("org_missing_read", StringComparison.Ordinal));
        Assert.Contains(violations, v => v.Contains("Screen.business.probe.Name", StringComparison.Ordinal));
    }

    [Fact]
    public void Only_the_extra_permission_of_the_read_can_enable_a_record_on_a_less_privileged_screen()
    {
        var read = new ReadCapability("org_probe", 1, Access.Business, [Permissions.Roles.Read], null,
            [new("id", "uuid", true)])
        {
            Exposure = CapabilityExposure.Organization,
            Routes = [],
            Screen = null,
        };
        var screen = new AssistantScreen("business.probe", Access.Business, "/org/probe/{id}")
        {
            Permissions = [Permissions.Users.Read],
        };
        var reads = new Dictionary<(string, int), ReadCapability> { [(read.Key, read.Version)] = read };
        string[] Issues(string? permission)
        {
            var record = new AssistantScreenRecord("probe", read.Key, read.Version, "id") { RequiredPermission = permission };
            return RecordViolations(screen with { Record = record }, record, reads).ToArray();
        }

        Assert.NotEmpty(Issues(null));
        Assert.NotEmpty(Issues(Permissions.Roles.Manage));
        Assert.Empty(Issues(Permissions.Roles.Read));
    }

    private static (AssistantScreen Screen, ResourceManager Texts)[] DeclaredScreens() =>
        CreateSources<IAssistantScreenSource>(ApplicationAssembly)
            .SelectMany(source => source.Screens.Select(screen => (screen, source.Texts)))
            .ToArray();

    private static IEnumerable<string> FrontendRouteScreenViolations(IReadOnlyList<FrontendRouteEntry> inventory,
        IReadOnlyList<(AssistantScreen Screen, ResourceManager Texts)> declared)
    {
        foreach (var (route, reason) in NoIconRoutes)
            if (string.IsNullOrWhiteSpace(reason))
                yield return $"NoIconRoutes[{route}]: falta el motivo de exclusión.";

        var byShape = declared
            .Where(entry => !entry.Screen.Route.Contains('?', StringComparison.Ordinal))
            .Select(entry => (entry.Screen.Access, Shape: NormalizeFrontendShape(entry.Screen.Route)))
            .ToHashSet();

        foreach (var route in inventory)
        {
            if (NoIconRoutes.ContainsKey(route.Path)) continue;
            var shape = NormalizeFrontendShape(route.Path);
            foreach (var access in route.Accesses)
            {
                if (!byShape.Contains((access, shape)))
                    yield return $"Ruta privada {route.Path} ({access}): falta declararla en un *ScreenSource o en NoIconRoutes con motivo.";
            }
        }
    }

    private static IEnumerable<string> ScreenDefinitionViolations(
        IReadOnlyList<(AssistantScreen Screen, ResourceManager Texts)> declared,
        IReadOnlyList<ReadCapability> reads)
    {
        var seenKeys = new HashSet<string>(StringComparer.Ordinal);
        var seenRoutes = new HashSet<(Access, string)>();
        var readsByKey = reads.ToDictionary(r => (r.Key, r.Version));

        foreach (var (screen, texts) in declared)
        {
            if (!seenKeys.Add(screen.Key))
                yield return $"Pantalla duplicada: {screen.Key}.";

            var routeKey = (screen.Access, NormalizeFrontendShapeWithQuery(screen.Route));
            if (!seenRoutes.Add(routeKey))
                yield return $"Pantalla {screen.Key}: la ruta {screen.Route} en {screen.Access} ya está declarada.";

            if (screen.Record is { } record)
                foreach (var violation in RecordViolations(screen, record, readsByKey))
                    yield return violation;

            foreach (var violation in ScreenTextViolations(screen.Key, texts))
                yield return violation;
        }
    }

    private static IEnumerable<string> RecordViolations(AssistantScreen screen, AssistantScreenRecord record,
        Dictionary<(string Key, int Version), ReadCapability> reads)
    {
        if (!reads.TryGetValue((record.Read, record.Version), out var read))
        {
            yield return $"Pantalla {screen.Key}: Record nombra la lectura {record.Read}@{record.Version}, que no existe.";
            yield break;
        }

        if (read.Access is { } readAccess && readAccess != screen.Access)
            yield return $"Pantalla {screen.Key}: Record usa {read.Key}@{read.Version} del acceso {readAccess} y la pantalla es {screen.Access}.";

        if (read.Module is not null && !screen.Modules.Contains(read.Module, StringComparer.Ordinal))
            yield return $"Pantalla {screen.Key}: Record usa {read.Key}@{read.Version} del módulo {read.Module}, que la pantalla no declara.";

        var parameterNames = read.Parameters.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (!parameterNames.Contains(record.Parameter))
            yield return $"Pantalla {screen.Key}: Record.Parameter '{record.Parameter}' no existe en {read.Key}@{read.Version}.";
        if (record.ParentParameter is { } parent && !parameterNames.Contains(parent))
            yield return $"Pantalla {screen.Key}: Record.ParentParameter '{parent}' no existe en {read.Key}@{read.Version}.";

        var allowedRequired = new HashSet<string>(StringComparer.Ordinal) { record.Parameter, "page", "pageSize" };
        if (record.ParentParameter is { } parentName) allowedRequired.Add(parentName);
        foreach (var extra in read.Parameters.Where(p => p.Required && !allowedRequired.Contains(p.Name)))
            yield return $"Pantalla {screen.Key}: la lectura {read.Key}@{read.Version} pide otro dato obligatorio ({extra.Name}).";

        if (!HasCompatibleScreenPermission(screen, read))
            yield return $"Pantalla {screen.Key}: ninguno de los permisos que abren la pantalla cubre los permisos de {read.Key}@{read.Version}.";
    }

    private static bool HasCompatibleScreenPermission(AssistantScreen screen, ReadCapability read)
    {
        var screenPaths = screen.AnyOfPermissions is { Count: > 0 } anyOf
            ? anyOf.Select(choice => EffectiveOf([.. screen.Permissions, choice])).ToArray()
            : [EffectiveOf(screen.Permissions)];

        // La pantalla puede abrirse sin la lectura. Solo se admite el permiso exacto de la ficha,
        // que el servidor vuelve a exigir al leer y que el front consulta antes de adjuntar el identificador.
        var required = read.PermissionsFor(screen.Access);
        var extra = screen.Record?.RequiredPermission;
        if (extra is not null && !required.Contains(extra, StringComparer.Ordinal)) return false;
        return screenPaths.Any(granted =>
            required.All(permission => permission == extra || granted.Contains(permission))
            && (read.AnyOfPermissions is not { Count: > 0 } readAnyOf || readAnyOf.Any(granted.Contains)));
    }

    private static IEnumerable<string> ScreenTextViolations(string key, ResourceManager texts)
    {
        var nameKey = $"Screen.{key}.Name";
        if (string.IsNullOrWhiteSpace(TryGetResource(texts, nameKey, SpanishCulture)))
            yield return $"Pantalla {key}: falta el texto en español {nameKey}.";
        if (string.IsNullOrWhiteSpace(TryGetResource(texts, nameKey, EnglishCulture)))
            yield return $"Pantalla {key}: falta el texto en inglés {nameKey}.";

        var ask1 = $"Screen.{key}.Ask.1";
        if (string.IsNullOrWhiteSpace(TryGetResource(texts, ask1, SpanishCulture)))
            yield return $"Pantalla {key}: falta la pregunta sugerida en español {ask1}.";
        if (string.IsNullOrWhiteSpace(TryGetResource(texts, ask1, EnglishCulture)))
            yield return $"Pantalla {key}: falta la pregunta sugerida en inglés {ask1}.";

        for (var i = 2; i <= 3; i++)
        {
            var askKey = $"Screen.{key}.Ask.{i}";
            var es = !string.IsNullOrWhiteSpace(TryGetResource(texts, askKey, SpanishCulture));
            var en = !string.IsNullOrWhiteSpace(TryGetResource(texts, askKey, EnglishCulture));
            if (es != en)
                yield return $"Pantalla {key}: {askKey} debe existir en español e inglés.";
        }
    }

    private static string? TryGetResource(ResourceManager texts, string key, CultureInfo culture)
    {
        try
        {
            return texts.GetString(key, culture);
        }
        catch (MissingManifestResourceException)
        {
            return null;
        }
    }

    private static FrontendRouteEntry[] LoadFrontendInventory()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(SolutionRoot.FullPath,
            "docs", "contracts", "frontend-routes.json")));
        var entries = new List<FrontendRouteEntry>();
        foreach (var element in document.RootElement.EnumerateArray())
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var path = element.GetString()!;
                entries.Add(new(path, InferAccesses(path)));
            }
            else if (element.ValueKind == JsonValueKind.Object)
            {
                var path = element.GetProperty("path").GetString()!;
                var accesses = element.TryGetProperty("accesses", out var list)
                    ? list.EnumerateArray().Select(item => Enum.Parse<Access>(item.GetString()!, ignoreCase: true)).ToArray()
                    : element.TryGetProperty("access", out var single) && single.ValueKind == JsonValueKind.String
                        ? [Enum.Parse<Access>(single.GetString()!, ignoreCase: true)]
                        : InferAccesses(path);
                entries.Add(new(path, accesses));
            }
        }
        return [.. entries];
    }

    private static Access[] InferAccesses(string path)
    {
        if (SharedPrivateRoutes.TryGetValue(path, out var shared)) return shared;
        if (path.StartsWith("/plataforma", StringComparison.Ordinal)) return [Access.Platform];
        if (path.StartsWith("/org", StringComparison.Ordinal)) return [Access.Business];
        return [Access.Consumer];
    }

    private static string NormalizeFrontendShape(string route)
    {
        var path = route.Split('?', 2)[0];
        return string.Join('/', path.Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(segment => segment.StartsWith(':') || (segment.StartsWith('{') && segment.EndsWith('}')) ? "{}" : segment.ToLowerInvariant()));
    }

    private static string NormalizeFrontendShapeWithQuery(string route)
    {
        var parts = route.Split('?', 2);
        var baseShape = NormalizeFrontendShape(parts[0]);
        if (parts.Length == 1) return baseShape;
        var queryName = parts[1].Split('=', 2)[0].ToLowerInvariant();
        return $"{baseShape}?{queryName}={{}}";
    }

    private sealed record FrontendRouteEntry(string Path, IReadOnlyList<Access> Accesses);
}
