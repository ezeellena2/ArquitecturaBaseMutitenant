using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using ArquitecturaBaseMultitenant.Domain.Authorization;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Comprueba que los recursos del núcleo no nombren a un módulo quitable: lo que es de WhatsApp, del asistente o de
/// Formularios vive en los recursos del módulo, así el núcleo sigue igual cuando se quita uno. Las palabras son fijas, para
/// encontrar los restos de un módulo ya retirado; los módulos instalados y sus permisos salen del código, así que un retiro
/// no obliga a tocar este test y un módulo nuevo sin su palabra lo hace fallar.
/// </summary>
public sealed partial class CoreTextsNeutralTests
{
    // `formcatalog` y `formrecord` son los prefijos de los tipos y los permisos de Formularios. Cada módulo instalado tiene que tener la suya.
    private static readonly string[] ModuleWords =
        ["helpdesk", "whatsapp", "asistente", "assistant", "formularios", "formcatalog", "formrecord", "integration", "integración", "integraciones"];

    // La auditoría persistida conserva sus textos al retirar Integraciones.
    private static readonly HashSet<string> PersistedAuditKeys =
    [
        "Actor.Integration", "Actor.IntegrationGeneric", "Entity.IntegrationCredential", "Entity.IntegrationCredentialRole",
        "SecurityEvent.IntegrationCredentialCreatedByOperator", "SecurityEvent.IntegrationCredentialRotatedByOperator",
        "SecurityEvent.IntegrationCredentialRevokedByOperator", "Field.integrationFeedbackRetentionDays",
    ];

    private const string AllModules = "all";

    // Los permisos de cada módulo instalado: las constantes de su clase anidada en `Permissions` y `PlatformPermissions`
    // (`Permissions.WhatsApp`, `PlatformPermissions.Assistant`), que salen con el módulo.
    private static readonly HashSet<string> InstalledModulePermissions =
    [
        .. ModulePermissions(typeof(Permissions), InstalledModules.Names),
        .. ModulePermissions(typeof(PlatformPermissions), InstalledModules.Names),
    ];

    // Reconoce `Forms` como palabra, segmento o CamelCase (`forms.read`, `Area.platformForms`, `FormsCatalogNotFound`,
    // `Manage forms`) sin marcar palabras del núcleo como `PlatformSettingsChanged`, `platforms`, `informs` o `transforms`.
    [GeneratedRegex(@"(?:(?<![A-Za-z])[Ff]|(?<=[a-z])F)orms(?![a-z])", RegexOptions.CultureInvariant)]
    private static partial Regex FormsWordPattern();

    [Fact]
    public void Core_resources_do_not_name_a_module()
    {
        var exceptions = DerivePermissionCatalogExceptions(Permissions.All, PlatformPermissions.All, InstalledModulePermissions);
        var offenders = FindOffenders(CoreEntries(), exceptions);

        Assert.True(offenders.Count == 0, "Textos del núcleo que nombran a un módulo:" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void Every_installed_module_is_recognized_by_a_module_word()
    {
        var uncovered = UncoveredModules(InstalledModules.Names);

        Assert.True(uncovered.Count == 0, "Módulos instalados que ninguna palabra de ModuleWords reconoce (sumá la suya): " + string.Join(", ", uncovered));
    }

    [Fact]
    public void Coverage_check_flags_an_installed_module_without_a_word() =>
        Assert.Equal(["Billing"], UncoveredModules(["Assistant", "Billing", "Forms", "WhatsApp"]));

    [Fact]
    public void Every_permission_catalog_exception_exists_in_both_languages()
    {
        var exceptions = DerivePermissionCatalogExceptions(Permissions.All, PlatformPermissions.All, InstalledModulePermissions);
        var spanish = Entries(Path.Combine(ResourcesRoot, "Permissions.resx")).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var english = Entries(Path.Combine(ResourcesRoot, "Permissions.en.resx")).Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var issues = FindPermissionCatalogIssues(spanish, english, exceptions);

        Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));
    }

    public static TheoryData<string> RemovalScenarios() => [.. InstalledModules.Names, AllModules];

    /// <summary>
    /// El retiro de cada módulo instalado, y de todos, sobre los catálogos y los resources de hoy: sacar sus permisos de la
    /// clase anidada y sus entradas de los dos <c>Permissions*.resx</c> deja la guarda en verde sin tocar este test.
    /// </summary>
    [Theory]
    [MemberData(nameof(RemovalScenarios))]
    public void Removing_a_module_from_catalogs_and_permission_resources_keeps_neutrality_and_parity_green(string removedModule)
    {
        IReadOnlyList<string> removedModules = removedModule == AllModules ? InstalledModules.Names : [removedModule];
        var removedOrg = ModulePermissions(typeof(Permissions), removedModules);
        var removedPlatform = ModulePermissions(typeof(PlatformPermissions), removedModules);
        var removedKeys = DerivePermissionCatalogExceptions(removedOrg, removedPlatform, InstalledModulePermissions);
        var exceptions = DerivePermissionCatalogExceptions(
            Permissions.All.Except(removedOrg, StringComparer.Ordinal),
            PlatformPermissions.All.Except(removedPlatform, StringComparer.Ordinal),
            InstalledModulePermissions);
        var entries = CoreEntries()
            .Where(entry => !(IsPermissionCatalog(entry.File) && removedKeys.Allows(entry.Key)))
            .ToList();

        Assert.Empty(FindOffenders(entries, exceptions));

        var spanish = entries.Where(entry => entry.File == "Permissions.resx").Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        var english = entries.Where(entry => entry.File == "Permissions.en.resx").Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);
        Assert.Empty(FindPermissionCatalogIssues(spanish, english, exceptions));
    }

    // Los controles van con datos sintéticos: los de un módulo real dejan de existir cuando se lo retira.
    private static readonly ResourceEntry[] SyntheticPermissionEntries =
    [
        new("Permissions.resx", "Area.users", "Usuarios"),
        new("Permissions.resx", "Permission.users.read", "Ver usuarios"),
        new("Permissions.resx", "Area.assistant", "Asistente"),
        new("Permissions.resx", "Permission.assistant.use", "Usar el asistente"),
        new("Permissions.resx", "Area.platformAssistant", "Asistente"),
        new("Permissions.resx", "Permission.platform.assistant.use", "Usar el asistente"),
        new("Permissions.resx", "Area.formcatalogs", "Catálogos"),
        new("Permissions.en.resx", "Permission.formcatalogs.read", "View catalogs"),
    ];

    [Fact]
    public void Removing_a_module_from_catalogs_but_leaving_keys_in_permissions_resources_fails_neutrality()
    {
        string[] moduleCodes = ["assistant.use", "formcatalogs.read", "platform.assistant.use"];
        var installed = DerivePermissionCatalogExceptions(
            ["users.read", "assistant.use", "formcatalogs.read"], ["platform.assistant.use"], moduleCodes);
        var removed = DerivePermissionCatalogExceptions(["users.read"], [], moduleCodes);

        Assert.Empty(FindOffenders(SyntheticPermissionEntries, installed));
        Assert.Equal(
            [
                "Permissions.resx: Area.assistant",
                "Permissions.resx: Permission.assistant.use",
                "Permissions.resx: Area.platformAssistant",
                "Permissions.resx: Permission.platform.assistant.use",
                "Permissions.resx: Area.formcatalogs",
                "Permissions.en.resx: Permission.formcatalogs.read",
            ],
            FindOffenders(SyntheticPermissionEntries, removed));
    }

    [Fact]
    public void Removing_a_module_from_permissions_resources_but_leaving_catalog_codes_fails_parity()
    {
        var exceptions = DerivePermissionCatalogExceptions(
            ["users.read", "whatsapp.manage"], ["platform.whatsapp.manage"], ["whatsapp.manage", "platform.whatsapp.manage"]);
        HashSet<string> withoutModule = ["Area.users", "Permission.users.read"];

        var issues = FindPermissionCatalogIssues(withoutModule, withoutModule, exceptions);

        Assert.Contains(issues, issue => issue.StartsWith("Permissions.resx no tiene:", StringComparison.Ordinal) && issue.Contains("Permission.whatsapp.manage", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.StartsWith("Permissions.en.resx no tiene:", StringComparison.Ordinal) && issue.Contains("PermissionDescription.platform.whatsapp.manage", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Contains("Area.platformwhatsapp", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("forms", true)]
    [InlineData("Forms", true)]
    [InlineData("forms.read", true)]
    [InlineData("Area.forms", true)]
    [InlineData("Forms.Catalog.NotFound", true)]
    [InlineData("FormsCatalogNotFound", true)]
    [InlineData("Manage forms", true)]
    [InlineData("Area.platformForms", true)]
    [InlineData("Formularios", true)]
    [InlineData("Ver formularios", true)]
    [InlineData("formcatalogs.read", true)]
    [InlineData("Area.formcatalogs", true)]
    [InlineData("FormCatalogNotFound", true)]
    [InlineData("formrecords.read", true)]
    [InlineData("Area.formrecords", true)]
    [InlineData("whatsapp.manage", true)]
    [InlineData("asistente", true)]
    [InlineData("assistant.use", true)]
    [InlineData("PlatformSettingsChanged", false)]
    [InlineData("SecurityEvent.PlatformSettingsChanged", false)]
    [InlineData("platforms", false)]
    [InlineData("Performed an action on", false)]
    [InlineData("LoginCodeFormat", false)]
    [InlineData("Información de la organización", false)]
    [InlineData("informs", false)]
    [InlineData("transforms", false)]
    public void Module_word_detection_catches_forms_without_false_positives_on_platform_words(string text, bool expected) =>
        Assert.Equal(expected, NamesModule(text));

    private sealed record ResourceEntry(string File, string Key, string Value);

    private sealed record PermissionCatalogExceptions(
        HashSet<string> ExactKeys,
        HashSet<string> PlatformAreaKeys)
    {
        public bool Allows(string key) =>
            ExactKeys.Contains(key) || PlatformAreaKeys.Contains(key);
    }

    private static List<string> UncoveredModules(IEnumerable<string> modules) =>
        modules.Where(module => !NamesModule(module)).ToList();

    private static HashSet<string> ModulePermissions(Type catalog, IEnumerable<string> modules)
    {
        var names = modules.ToHashSet(StringComparer.Ordinal);
        return catalog.GetNestedTypes(BindingFlags.Public)
            .Where(type => names.Contains(type.Name))
            .SelectMany(PermissionConstants)
            .ToHashSet(StringComparer.Ordinal);
    }

    private static IEnumerable<string> PermissionConstants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)
            .Concat(type.GetNestedTypes(BindingFlags.Public).SelectMany(PermissionConstants));

    // El catálogo de permisos es del núcleo y nombra los permisos de los módulos instalados: las excepciones salen de los
    // permisos del catálogo que son de un módulo, así que se van con él y una clave olvidada en `Permissions.resx` o
    // `Permissions.en.resx` falla.
    private static PermissionCatalogExceptions DerivePermissionCatalogExceptions(
        IEnumerable<string> organizationPermissions,
        IEnumerable<string> platformPermissions,
        ICollection<string> modulePermissions)
    {
        var exactKeys = new HashSet<string>(StringComparer.Ordinal);
        var platformAreaKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var code in organizationPermissions.Where(modulePermissions.Contains))
        {
            exactKeys.Add($"Area.{AreaOf(code)}");
            exactKeys.Add($"Permission.{code}");
            exactKeys.Add($"PermissionDescription.{code}");
        }

        foreach (var code in platformPermissions.Where(modulePermissions.Contains))
        {
            exactKeys.Add($"Permission.{code}");
            exactKeys.Add($"PermissionDescription.{code}");
            if (PlatformAreaKeyOf(code) is { } areaKey) platformAreaKeys.Add(areaKey);
        }

        return new PermissionCatalogExceptions(exactKeys, platformAreaKeys);
    }

    private static List<string> FindOffenders(IEnumerable<ResourceEntry> entries, PermissionCatalogExceptions exceptions) =>
        entries
            .Where(entry => !(IsPermissionCatalog(entry.File) && exceptions.Allows(entry.Key)))
            .Where(entry => !IsPersistedText(entry))
            .Where(entry => NamesModule(entry.Key) || NamesModule(entry.Value))
            .Select(entry => $"{entry.File}: {entry.Key}")
            .ToList();

    private static bool IsPersistedText(ResourceEntry entry) =>
        entry.File is "Audit.resx" or "Audit.en.resx" && PersistedAuditKeys.Contains(entry.Key);

    private static List<string> FindPermissionCatalogIssues(
        IReadOnlySet<string> spanishKeys,
        IReadOnlySet<string> englishKeys,
        PermissionCatalogExceptions exceptions)
    {
        var issues = new List<string>();
        AddMissingExactKeys(issues, "Permissions.resx", spanishKeys, exceptions.ExactKeys);
        AddMissingExactKeys(issues, "Permissions.en.resx", englishKeys, exceptions.ExactKeys);
        AddPlatformAreaIssues(issues, spanishKeys, englishKeys, exceptions.PlatformAreaKeys);
        return issues;
    }

    private static void AddMissingExactKeys(List<string> issues, string file, IReadOnlySet<string> keys, IEnumerable<string> expected)
    {
        var missing = expected.Where(key => !keys.Contains(key)).OrderBy(key => key, StringComparer.Ordinal).ToList();
        if (missing.Count > 0) issues.Add($"{file} no tiene: {string.Join(", ", missing)}");
    }

    private static void AddPlatformAreaIssues(
        List<string> issues,
        IReadOnlySet<string> spanishKeys,
        IReadOnlySet<string> englishKeys,
        IEnumerable<string> expectedAreas)
    {
        foreach (var area in expectedAreas.OrderBy(key => key, StringComparer.OrdinalIgnoreCase))
        {
            var esMatches = spanishKeys.Where(key => string.Equals(key, area, StringComparison.OrdinalIgnoreCase)).ToList();
            var enMatches = englishKeys.Where(key => string.Equals(key, area, StringComparison.OrdinalIgnoreCase)).ToList();
            if (esMatches.Count != 1) issues.Add($"Permissions.resx no tiene una clave única para {area}");
            if (enMatches.Count != 1) issues.Add($"Permissions.en.resx no tiene una clave única para {area}");
            if (esMatches.Count == 1 && enMatches.Count == 1 && !string.Equals(esMatches[0], enMatches[0], StringComparison.Ordinal))
                issues.Add($"El nombre de área difiere entre idiomas: {esMatches[0]} vs {enMatches[0]}");
        }
    }

    private static string ResourcesRoot =>
        Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Application", "Resources");

    private static IEnumerable<string> CoreResources() =>
        Directory.EnumerateFiles(ResourcesRoot, "*.resx", SearchOption.TopDirectoryOnly);

    private static IEnumerable<ResourceEntry> CoreEntries() =>
        CoreResources()
            .SelectMany(path => Entries(path).Select(entry => new ResourceEntry(Path.GetFileName(path), entry.Key, entry.Value)));

    private static IEnumerable<(string Key, string Value)> Entries(string path) =>
        XDocument.Load(path).Root!.Elements("data")
            .Select(data => (data.Attribute("name")!.Value, data.Element("value")?.Value ?? string.Empty));

    private static bool IsPermissionCatalog(string file) =>
        file is "Permissions.resx" or "Permissions.en.resx";

    private static string AreaOf(string permission)
    {
        var dot = permission.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 ? permission[..dot] : permission;
    }

    private static string? PlatformAreaKeyOf(string permission)
    {
        const string prefix = "platform.";
        if (!permission.StartsWith(prefix, StringComparison.Ordinal)) return null;
        var rest = permission[prefix.Length..];
        var dot = rest.IndexOf('.', StringComparison.Ordinal);
        return dot > 0 ? $"Area.platform{rest[..dot]}" : null;
    }

    private static bool NamesModule(string text) =>
        ModuleWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase))
        || FormsWordPattern().IsMatch(text);
}
