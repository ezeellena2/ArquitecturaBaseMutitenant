using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-58: la guía de retiro de un módulo nombra lo que queda y deja de compilar o de pasar cuando se lo quita. Con el módulo se van
/// sus carpetas (<c>Modules/&lt;M&gt;</c> de cada proyecto, <c>Domain/&lt;M&gt;</c>, <c>Domain.UnitTests/&lt;M&gt;</c> y las de
/// <c>TestFeatures</c> que empiezan con su nombre), y con ellas los namespaces que solo declaran ellas. Un archivo de <c>src</c>,
/// <c>tests</c> o <c>tools</c> que queda afuera y usa uno de esos namespaces o el grupo de permisos del módulo
/// (<c>Permissions.&lt;M&gt;</c> o <c>PlatformPermissions.&lt;M&gt;</c>, que la receta saca del catálogo), o un tipo que declara un
/// archivo de <c>tests</c> o de <c>tools</c> de esos (que la guía suele borrar), rompe el build: la guía lo tiene que nombrar. También
/// nombra cada miembro del catálogo que lista el grupo, cada ítem de un <c>.csproj</c> con la ruta literal de un archivo de esas
/// carpetas, cada ficha que nombra uno de sus tests o archivos, que controla <c>HarnessTests</c>, y cada artículo de ayuda del módulo,
/// que vive en las carpetas del Asistente. Los módulos salen de
/// <see cref="InstalledModules"/>, y los usos, de los tokens de Roslyn: un comentario o un texto no cuentan.
/// </summary>
public sealed class ModuleRemovalGuideTests
{
    // La guía de retiro de cada módulo, en docs/guides. Un módulo instalado sin su fila falla.
    private static readonly Dictionary<string, string> Guides = new(StringComparer.Ordinal)
    {
        ["Assistant"] = "quitar-asistente.md",
        ["Forms"] = "quitar-formularios.md",
        ["Helpdesk"] = "quitar-soporte.md",
        ["Integrations"] = "quitar-integraciones.md",
        ["WhatsApp"] = "quitar-whatsapp.md",
    };

    // Módulos declarados quitables cuya guía de retiro todavía no se escribió.
    private static readonly HashSet<string> PendingGuides = new(StringComparer.Ordinal);

    private static readonly Lazy<SourceFile[]> Sources = new(() => ReadSources(SolutionRoot.FullPath));

    private static readonly string FrontRoot = Path.GetFullPath(Path.Combine(SolutionRoot.FullPath, "..", "ArquitecturaBaseMutitenantFront"));

    [Fact]
    public void Every_installed_module_has_its_removal_guide()
    {
        var issues = GuideIssues(InstalledModules.Names, Guides, PendingGuides, guide => File.Exists(GuidePath(guide)));

        Assert.True(issues.Count == 0, string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Guide_check_flags_a_module_without_a_guide_and_a_pending_guide_that_already_exists()
    {
        var guides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Billing"] = "quitar-facturacion.md",
            ["Forms"] = "quitar-formularios.md",
            ["WhatsApp"] = "quitar-whatsapp.md",
        };

        var issues = GuideIssues(["Billing", "Forms", "Reports", "WhatsApp"], guides, new HashSet<string>(StringComparer.Ordinal) { "Forms" },
            guide => guide != "quitar-facturacion.md");

        Assert.Equal(3, issues.Count);
        Assert.Contains(issues, issue => issue.Contains("quitar-facturacion.md", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Contains("quitar-formularios.md", StringComparison.Ordinal));
        Assert.Contains(issues, issue => issue.Contains("Reports", StringComparison.Ordinal));
    }

    [Fact]
    public void Files_that_use_a_module_from_outside_its_folders_are_named_in_its_removal_guide()
    {
        var modules = InstalledModules.Names;
        var issues = GuidedModules(modules)
            .SelectMany(entry => UnnamedCrossReferences(Sources.Value, entry.Module, modules, entry.Text)
                .Select(path => $"{entry.Guide}: {path}"))
            .ToList();

        Assert.True(issues.Count == 0, "Usan el módulo desde afuera de sus carpetas y su guía de retiro no los nombra:"
            + Environment.NewLine + string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Project_items_with_a_literal_path_inside_a_module_are_named_in_its_removal_guide()
    {
        var modules = InstalledModules.Names;
        var projects = new[] { "src", "tests", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, folder), "*.csproj", SearchOption.AllDirectories))
            .Select(path => (Path: Relative(SolutionRoot.FullPath, path), Xml: File.ReadAllText(path)))
            .ToList();
        var issues = GuidedModules(modules)
            .SelectMany(entry => UnnamedLiteralItems(projects, entry.Module, modules, entry.Text).Select(path => $"{entry.Guide}: {path}"))
            .ToList();

        Assert.True(issues.Count == 0, "Un .csproj nombra un archivo de la carpeta del módulo y su guía de retiro no lo dice:"
            + Environment.NewLine + string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Permission_catalog_members_that_list_a_module_group_are_named_in_its_removal_guide()
    {
        var catalogs = Directory.EnumerateFiles(
                Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Domain", "Authorization"), "*.cs")
            .Select(File.ReadAllText)
            .ToList();
        var issues = GuidedModules(InstalledModules.Names)
            .SelectMany(entry => UnnamedCatalogMembers(catalogs, entry.Module, entry.Text).Select(member => $"{entry.Guide}: {member}"))
            .ToList();

        Assert.True(issues.Count == 0, "Un miembro del catálogo de permisos lista el grupo del módulo y su guía de retiro no lo nombra:"
            + Environment.NewLine + string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Documents_that_name_a_module_test_or_file_are_named_in_its_removal_guide()
    {
        var modules = InstalledModules.Names;
        var documents = Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "docs", "rules"), "*.md")
            .Where(path => Path.GetFileName(path) != "README.md")
            .Concat(Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "docs", "despliegue"), "*.md"))
            .Select(path => (Path: Relative(SolutionRoot.FullPath, path), Text: File.ReadAllText(path)))
            .ToList();
        var issues = GuidedModules(modules)
            .SelectMany(entry => UnnamedDocuments(documents, Sources.Value, FrontTests(entry.Module), entry.Module, modules, entry.Text)
                .Select(path => $"{entry.Guide}: {path}"))
            .ToList();

        Assert.True(issues.Count == 0, "Una ficha nombra un test o un archivo del módulo y su guía de retiro no la nombra:"
            + Environment.NewLine + string.Join(Environment.NewLine, issues));
    }

    // El Asistente queda afuera: se lleva el árbol de artículos entero, y sin él no hay manifiesto.
    [Fact]
    public void Help_articles_of_a_module_are_named_in_its_removal_guide()
    {
        var articles = Path.Combine(SolutionRoot.FullPath, "src", "ArquitecturaBaseMultitenant.Infrastructure", "Modules", "Assistant", "Help", "Articles");
        var manifests = Directory.Exists(articles)
            ? Directory.GetFiles(articles, "index.json", SearchOption.AllDirectories).Select(File.ReadAllText).ToArray() : [];
        var issues = GuidedModules(InstalledModules.Names.Where(module => module != "Assistant"))
            .SelectMany(entry => manifests.SelectMany(manifest => UnnamedHelpTopics(manifest, entry.Module, entry.Text)
                .Select(topic => $"{entry.Guide}: {topic}")))
            .ToList();

        Assert.True(issues.Count == 0, "Un artículo de ayuda es del módulo y su guía de retiro no lo nombra:"
            + Environment.NewLine + string.Join(Environment.NewLine, issues));
    }

    [Fact]
    public void Detector_flags_a_file_that_uses_a_module_from_outside_its_folders_unless_its_guide_names_it()
    {
        string[] modules = ["Billing", "Other"];
        SourceFile[] files =
        [
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Application/Modules/Billing/Services/Invoices.cs",
                "namespace ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; public sealed class Invoices;"),
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Domain/Billing/Invoice.cs",
                "namespace ArquitecturaBaseMultitenant.Domain.Billing; public sealed class Invoice;"),
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Api/Program.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services;"),
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Application/Modules/Other/Services/OtherPolicy.cs",
                "namespace ArquitecturaBaseMultitenant.Application.Modules.Other.Services; class OtherPolicy { string Needed => Permissions.Billing.Read; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/BillingBrowser/Control.cs",
                "namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.BillingBrowser; public static class Control;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Billing/Shared.Billing.cs",
                "namespace ArquitecturaBaseMultitenant.Api.IntegrationTests; public sealed partial class Shared;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/Shared.cs",
                "namespace ArquitecturaBaseMultitenant.Api.IntegrationTests; public sealed partial class Shared;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Billing/InvoicesTests.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tests; class InvoicesTests;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Application.UnitTests/Core/UsingTests.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tests; class UsingTests;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Common/QualifiedTests.cs",
                "namespace Tests; class QualifiedTests { object Value => new global::ArquitecturaBaseMultitenant.Domain.Billing.Invoice(); }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/CrossTests.cs",
                "namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Other; class CrossTests { object Value => Domain.Billing.Invoice.Empty; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Core/MentionsTests.cs",
                "// using ArquitecturaBaseMultitenant.Domain.Billing;\nnamespace ArquitecturaBaseMultitenant.Api.IntegrationTests; class MentionsTests"
                + " { /* Invoice, Modules/Billing */ object Member => this.Domain.Billing; string Word => \"Billing and invoices\"; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Core/PartialTests.cs",
                "using ArquitecturaBaseMultitenant.Api.IntegrationTests; namespace Tests; class PartialTests;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/PermissionTests.cs",
                "namespace Tests; class PermissionTests { string[] Held => [Permissions.Billing.Read, PlatformPermissions.Users.Read]; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Billing/BillingPermissionTests.cs",
                "namespace Tests; class BillingPermissionTests { string Held => Permissions.Billing.Read; }"),
            SourceFile.Parse("tools/ArquitecturaBaseMultitenant.RealE2ESetup/NamedCommand.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tools; class NamedCommand;"),
            SourceFile.Parse("tools/ArquitecturaBaseMultitenant.RealE2ESetup/Program.cs",
                "using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.BillingBrowser;"),
        ];
        const string guide = "Borrá `NamedCommand` y, de `Api/Program.cs`, la línea del módulo.";

        Assert.Equal(
            [
                "src/ArquitecturaBaseMultitenant.Application/Modules/Other/Services/OtherPolicy.cs",
                "tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/CrossTests.cs",
                "tests/ArquitecturaBaseMultitenant.Application.UnitTests/Core/UsingTests.cs",
                "tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/PermissionTests.cs",
                "tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Common/QualifiedTests.cs",
                "tools/ArquitecturaBaseMultitenant.RealE2ESetup/Program.cs",
            ],
            UnnamedCrossReferences(files, "Billing", modules, guide));
        Assert.DoesNotContain("tools/ArquitecturaBaseMultitenant.RealE2ESetup/Program.cs",
            UnnamedCrossReferences(files, "Billing", modules, guide + " De `RealE2ESetup/Program.cs`, su rama."));
    }

    [Fact]
    public void Detector_flags_who_uses_a_type_declared_by_a_file_that_the_guide_deletes()
    {
        string[] modules = ["Billing", "Other"];
        SourceFile[] files =
        [
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Application/Modules/Billing/Services/Invoices.cs",
                "namespace ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; public sealed class Invoices;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/OtherActions/BillingScenarios.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tests.OtherActions;"
                + " internal sealed class BillingScenarios : IScenarioSource { private sealed record Row(string Name); }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/BatteryTests.cs",
                "namespace Tests.Other; class BatteryTests { IScenarioSource[] All => [new BillingScenarios()]; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/RowTests.cs",
                "namespace Tests.Other; class RowTests { object Value => new Row(); }"),
            SourceFile.Parse("tools/ArquitecturaBaseMultitenant.RealE2ESetup/BillingCommand.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tools; static class BillingCommand;"),
            SourceFile.Parse("tools/ArquitecturaBaseMultitenant.RealE2ESetup/Host.cs",
                "namespace Tools; static class Host { Task Run() => BillingCommand.RunAsync(); }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/ChannelTests.cs",
                "using ArquitecturaBaseMultitenant.Application.Modules.Billing.Services; namespace Tests.Other; class ChannelTests"
                + " { internal sealed class FakeChannel; }"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/HelperTests.cs",
                "namespace Tests.Other; class HelperTests { object Channel => new ChannelTests.FakeChannel(); }"),
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Application/Modules/Other/Services/OtherPolicy.cs",
                "namespace ArquitecturaBaseMultitenant.Application.Modules.Other.Services; class OtherPolicy { string Needed => Permissions.Billing.Read; }"),
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Application/Modules/Other/Services/OtherService.cs",
                "namespace ArquitecturaBaseMultitenant.Application.Modules.Other.Services; class OtherService(OtherPolicy policy);"),
        ];
        const string guide = """
            | Qué queda afuera | Qué hacés |
            |---|---|
            | `Api.IntegrationTests/TestFeatures/OtherActions/BillingScenarios.cs` | Lo borrás: es el escenario del módulo. |
            | `Api.IntegrationTests/Modules/Other/ChannelTests.cs` | Sacás el `using` del módulo. |
            | `src/ArquitecturaBaseMultitenant.Application/Modules/Other/Services/OtherPolicy.cs` | Sacás el brazo del grupo. |

            En `RealE2ESetup` borrá `tools/ArquitecturaBaseMultitenant.RealE2ESetup/BillingCommand.cs`.
            """;

        Assert.Equal(
            [
                "tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Other/BatteryTests.cs",
                "tools/ArquitecturaBaseMultitenant.RealE2ESetup/Host.cs",
            ],
            UnnamedCrossReferences(files, "Billing", modules, guide));
    }

    [Fact]
    public void Detector_flags_a_project_item_with_a_literal_path_inside_a_module_unless_its_guide_names_the_file()
    {
        (string Path, string Xml)[] projects =
        [
            ("src/ArquitecturaBaseMultitenant.Infrastructure/ArquitecturaBaseMultitenant.Infrastructure.csproj",
                """
                <Project>
                  <ItemGroup>
                    <EmbeddedResource Include="Modules\Billing\ReferenceData\*.json" />
                    <EmbeddedResource Include="Modules\Billing\Fonts\Invoice.ttf" LogicalName="Billing.Invoice.ttf" />
                    <EmbeddedResource Include="Modules\Billing\Help\index.json" />
                    <EmbeddedResource Include="Modules\Other\rates.json" />
                    <None Include="..\..\docs\billing.md" />
                  </ItemGroup>
                </Project>
                """),
        ];

        Assert.Equal(["src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Billing/Fonts/Invoice.ttf"],
            UnnamedLiteralItems(projects, "Billing", ["Billing", "Other"], "Sacá la línea de `Help/index.json`."));
    }

    [Fact]
    public void Detector_flags_each_catalog_member_that_lists_the_module_group_unless_its_guide_names_it()
    {
        const string catalog = """
            namespace ArquitecturaBaseMultitenant.Domain.Authorization;
            public static class Permissions
            {
                public static class Users { public const string Read = "users.read"; }
                public static class Billing { public const string Read = "invoices.read"; public const string Manage = "invoices.manage"; }
                public static IReadOnlyCollection<string> OrganizationScoped { get; } = [Users.Read, Billing.Read, Billing.Manage];
                public static IReadOnlyDictionary<string, IReadOnlyCollection<string>> Includes { get; } =
                    new Dictionary<string, IReadOnlyCollection<string>> { [Billing.Manage] = [Billing.Read] };
                private static readonly string[] Seeded = [Permissions.Billing.Read];
                public static IReadOnlyCollection<string> All { get; } = [.. OrganizationScoped];
            }
            public static class PlatformPermissions
            {
                public static class Billing { public const string Read = "platform.invoices.read"; }
                public static IReadOnlyCollection<string> Codes { get; } = [Billing.Read];
            }
            """;

        Assert.Equal(["Permissions.Includes", "Permissions.Seeded", "PlatformPermissions.Codes"],
            UnnamedCatalogMembers([catalog], "Billing", "Sacá la clase `Billing` y sus entradas de `OrganizationScoped`."));
    }

    [Fact]
    public void Detector_flags_a_document_that_names_a_module_test_or_file_unless_its_guide_names_it()
    {
        string[] modules = ["Billing", "Other"];
        SourceFile[] files =
        [
            SourceFile.Parse("src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Billing/InvoiceLeaseStore.cs",
                "namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Billing; internal sealed class InvoiceLeaseStore;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Billing/InvoicesTests.cs",
                "namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Billing; public sealed class InvoicesTests;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Billing/ModuleControllersTests.cs",
                "namespace ArquitecturaBaseMultitenant.ArchitectureTests; public sealed partial class ModuleControllersTests;"),
            SourceFile.Parse("tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleControllersTests.cs",
                "namespace ArquitecturaBaseMultitenant.ArchitectureTests; public sealed partial class ModuleControllersTests;"),
        ];
        (string Path, string Text)[] documents =
        [
            ("docs/rules/paginado.md", "## Lo verifica\n- `InvoicesTests.Pages` (E15): cada página."),
            ("docs/rules/concurrencia.md", "## Copiá de\n- [`InvoiceLeaseStore.cs`](../../src/X/Modules/Billing/InvoiceLeaseStore.cs)"),
            ("docs/rules/modulos.md", "## Lo verifica\n- `ModuleControllersTests` (E8)"),
            ("docs/rules/front.md", "## Lo verifica\n- `InvoicesPage.test.tsx` (E15)"),
            ("docs/rules/enlace.md", "## Detalle\n[lector](../../src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Billing/Readers)"),
            ("docs/rules/prosa.md", "## Cómo se hace\n- `InvoicesTests` y `Modules/Billing/InvoiceLeaseStore.cs` lo cuentan.\n## Lo verifica\n- `OtherTests` (E1)"),
            ("docs/operations/configuracion.md", "Las facturas de Billing se configuran en `Billing:Invoices`."),
        ];

        Assert.Equal(["docs/rules/enlace.md", "docs/rules/front.md", "docs/rules/paginado.md"],
            UnnamedDocuments(documents, files, ["InvoicesPage.test.tsx"], "Billing", modules,
                "Ajustá `docs/rules/concurrencia.md` y `docs/operations/configuracion.md`."));
    }

    [Fact]
    public void Detector_flags_each_help_topic_of_the_module_unless_its_guide_names_it_or_its_prefix()
    {
        const string manifest = """
            [
              { "topicKey": "billing.invoices", "module": "billing" },
              { "topicKey": "platform.rates", "module": "billing" },
              { "topicKey": "platform.modules", "module": null },
              { "topicKey": "other.home", "module": "other" }
            ]
            """;

        Assert.Equal(["billing.invoices", "platform.rates"], UnnamedHelpTopics(manifest, "Billing", "Borrá los artículos del módulo."));
        Assert.Equal(["platform.rates"], UnnamedHelpTopics(manifest, "Billing", "Sacá las entradas `billing.*`."));
        Assert.Empty(UnnamedHelpTopics(manifest, "Billing", "Sacá las entradas `billing.*` y `platform.rates`."));
    }

    private static List<string> GuideIssues(IEnumerable<string> modules, Dictionary<string, string> guides,
        HashSet<string> pending, Func<string, bool> exists)
    {
        var issues = new List<string>();
        foreach (var module in modules)
        {
            if (!guides.TryGetValue(module, out var guide))
                issues.Add($"El módulo {module} no tiene su guía de retiro en {nameof(Guides)}.");
            else if (pending.Contains(module) && exists(guide))
                issues.Add($"docs/guides/{guide} ya existe: sacá {module} de {nameof(PendingGuides)}.");
            else if (!pending.Contains(module) && !exists(guide))
                issues.Add($"Falta docs/guides/{guide}, la guía de retiro de {module}.");
        }

        return issues;
    }

    private static IEnumerable<(string Module, string Guide, string Text)> GuidedModules(IEnumerable<string> modules)
    {
        foreach (var module in modules)
        {
            if (Guides.TryGetValue(module, out var guide) && !PendingGuides.Contains(module) && File.Exists(GuidePath(guide)))
                yield return (module, guide, File.ReadAllText(GuidePath(guide)));
        }
    }

    // Los namespaces que solo declaran las carpetas del módulo desaparecen con él; un archivo que queda afuera y usa uno, o el grupo
    // de permisos del módulo, lo tiene que nombrar la guía, por su ruta dentro del proyecto o, si es único, por su nombre. Si la guía
    // lo borra, quien usa un tipo que declara también se nombra.
    private static List<string> UnnamedCrossReferences(IReadOnlyCollection<SourceFile> files, string module,
        IReadOnlyCollection<string> modules, string guide)
    {
        var inside = files.Where(file => OwnerOf(file.RelativePath, modules) == module).ToArray();
        var outside = files.Except(inside).ToArray();
        var owned = inside.SelectMany(file => file.Declared).ToHashSet(StringComparer.Ordinal);
        owned.ExceptWith(outside.SelectMany(file => file.Declared));
        var segments = owned.SelectMany(name => name.Split('.')).ToHashSet(StringComparer.Ordinal);
        var users = outside.Where(file => file.Uses(owned, segments) || file.UsesPermissionGroup(module)).ToArray();
        var repeatedStems = files.GroupBy(file => Path.GetFileNameWithoutExtension(file.RelativePath), StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);
        var deleted = users.Where(file => IsDeletedBy(guide, file.RelativePath, repeatedStems)).ToArray();
        var carried = OwnedTypes(deleted, files.Except(deleted));
        var dependents = outside.Except(users).Where(file => file.Identifiers.Overlaps(carried));

        return users.Concat(dependents)
            .Where(file => !IsNamedIn(guide, file.RelativePath, repeatedStems))
            .Select(file => file.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Los tipos de primer nivel que declaran unos archivos y ningún otro (una clase parcial repartida no es de nadie).
    private static HashSet<string> OwnedTypes(IEnumerable<SourceFile> owners, IEnumerable<SourceFile> others)
    {
        var types = owners.SelectMany(file => file.TopLevelTypes).ToHashSet(StringComparer.Ordinal);
        types.ExceptWith(others.SelectMany(file => file.Types));
        return types;
    }

    // La receta saca del catálogo la clase del grupo (Permissions.Forms): cada miembro del catálogo que la nombra deja de compilar,
    // y la guía dice cuál es.
    private static List<string> UnnamedCatalogMembers(IEnumerable<string> catalogs, string module, string guide) =>
        catalogs
            .SelectMany(text => CSharpSyntaxTree.ParseText(text).GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            .Where(catalog => catalog.Members.OfType<ClassDeclarationSyntax>().Any(group => group.Identifier.ValueText == module))
            .SelectMany(catalog => catalog.Members
                .Where(member => member is not ClassDeclarationSyntax group || group.Identifier.ValueText != module)
                .Where(member => member.DescendantNodes().OfType<MemberAccessExpressionSyntax>()
                    .Any(access => NamesGroup(access.Expression, catalog.Identifier.ValueText, module)))
                .Select(member => (Catalog: catalog.Identifier.ValueText, Member: MemberName(member))))
            .Where(entry => !NamesWord(guide, entry.Member))
            .Select(entry => $"{entry.Catalog}.{entry.Member}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    private static bool NamesGroup(ExpressionSyntax expression, string catalog, string module) => expression switch
    {
        IdentifierNameSyntax name => name.Identifier.ValueText == module,
        MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax outer, Name: IdentifierNameSyntax inner } =>
            outer.Identifier.ValueText == catalog && inner.Identifier.ValueText == module,
        _ => false,
    };

    private static string MemberName(MemberDeclarationSyntax member) => member switch
    {
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        FieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.ValueText,
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        BaseTypeDeclarationSyntax type => type.Identifier.ValueText,
        _ => member.Kind().ToString(),
    };

    // La guía nombra cada tema del manifiesto o todos los de un prefijo (`forms.*`).
    private static List<string> UnnamedHelpTopics(string manifest, string module, string guide)
    {
        using var articles = JsonDocument.Parse(manifest);
        return articles.RootElement.EnumerateArray()
            .Where(article => string.Equals(article.GetProperty("module").GetString(), module, StringComparison.OrdinalIgnoreCase))
            .Select(article => article.GetProperty("topicKey").GetString()!)
            .Where(topic => !guide.Contains($"`{topic}`", StringComparison.Ordinal) && !guide.Contains($"`{topic.Split('.')[0]}.*`", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Las fichas nombran tests y archivos que se van con el módulo (los suyos, los del front en src/modules/<m> y los enlaces a sus
    // carpetas) donde HarnessTests los busca: la guía nombra cada ficha, por su ruta, para ajustarla en la copia.
    private static List<string> UnnamedDocuments(IEnumerable<(string Path, string Text)> documents, IReadOnlyCollection<SourceFile> files,
        IEnumerable<string> frontTests, string module, IReadOnlyCollection<string> modules, string guide)
    {
        var inside = files.Where(file => OwnerOf(file.RelativePath, modules) == module).ToArray();
        var outside = files.Except(inside).ToArray();
        var names = inside.Select(file => Path.GetFileName(file.RelativePath)).ToHashSet(StringComparer.Ordinal);
        names.ExceptWith(outside.Select(file => Path.GetFileName(file.RelativePath)));
        names.UnionWith(OwnedTypes(inside.Where(file => file.RelativePath.StartsWith("tests/", StringComparison.Ordinal)), outside)
            .Where(name => name.EndsWith("Tests", StringComparison.Ordinal)));
        names.UnionWith(frontTests);
        var folder = new Regex($@"/(?:Modules/{Regex.Escape(module)}|modules/{Regex.Escape(module.ToLowerInvariant())})/",
            RegexOptions.CultureInvariant);

        return documents
            .Select(document => (document.Path, Text: ControlledText(document.Path, document.Text)))
            .Where(document => DocumentWords(document.Text).Overlaps(names) || folder.IsMatch(document.Text))
            .Where(document => !guide.Contains(document.Path, StringComparison.Ordinal))
            .Select(document => document.Path)
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    // Lo que controla HarnessTests: de una ficha, sus secciones «Copiá de» y «Lo verifica» y sus enlaces; de configuracion.md, todo.
    private static string ControlledText(string path, string text)
    {
        if (!path.StartsWith("docs/rules/", StringComparison.Ordinal)) return text;
        var (section, kept) = (string.Empty, new List<string>());
        foreach (var line in text.Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal)) section = line[3..].Trim();
            else if (section is "Copiá de" or "Lo verifica") kept.Add(line);
        }

        kept.AddRange(Regex.Matches(text, @"\]\((?<target>[^)\s]+)\)", RegexOptions.CultureInvariant)
            .Select(match => match.Groups["target"].Value));
        return string.Join('\n', kept);
    }

    // Cada palabra con puntos de un documento (InvoiceLeaseStore.cs, InvoicesPage.test.tsx), y también sus partes (InvoicesTests.Pages).
    private static HashSet<string> DocumentWords(string text) =>
        Regex.Matches(text, @"[A-Za-z0-9_][A-Za-z0-9_.-]*", RegexOptions.CultureInvariant)
            .Select(match => match.Value.TrimEnd('.', '-'))
            .SelectMany(word => word.Split('.').Prepend(word))
            .ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> FrontTests(string module)
    {
        var folder = Path.Combine(FrontRoot, "src", "modules", module.ToLowerInvariant());
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.test.*", SearchOption.AllDirectories).Select(Path.GetFileName).OfType<string>()
            : [];
    }

    // Un ítem con ruta literal (sin comodines) entra al build aunque el archivo ya no exista: el compilador falla al leerlo.
    private static List<string> UnnamedLiteralItems(IEnumerable<(string Path, string Xml)> projects, string module,
        IReadOnlyCollection<string> modules, string guide) =>
        projects
            .SelectMany(project => XDocument.Parse(project.Xml).Descendants()
                .Select(element => element.Attribute("Include")?.Value)
                .OfType<string>()
                .SelectMany(include => include.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Where(include => !include.Contains('*', StringComparison.Ordinal) && !include.Contains("$(", StringComparison.Ordinal))
                .Select(include => Combine(project.Path[..project.Path.LastIndexOf('/')], include)))
            .Where(path => OwnerOf(path, modules) == module && !NamesWord(guide, Path.GetFileName(path)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

    // El módulo dueño de una ruta del repositorio: Modules/<M>, el primer nivel de Domain y de Domain.UnitTests, y las
    // carpetas de TestFeatures que empiezan con su nombre (TestFeatures/AssistantBrowser es del Asistente).
    private static string? OwnerOf(string relativePath, IReadOnlyCollection<string> modules)
    {
        var folders = relativePath.Split('/')[..^1];
        for (var index = 0; index + 1 < folders.Length; index++)
        {
            var folder = folders[index + 1];
            var owner = folders[index] switch
            {
                "Modules" => modules.FirstOrDefault(module => folder == module),
                "TestFeatures" => modules.Where(module => folder.StartsWith(module, StringComparison.Ordinal)).MaxBy(module => module.Length),
                "ArquitecturaBaseMultitenant.Domain" or "ArquitecturaBaseMultitenant.Domain.UnitTests" when index == 1 =>
                    modules.FirstOrDefault(module => folder == module),
                _ => null,
            };
            if (owner is not null) return owner;
        }

        return null;
    }

    // La guía borra un archivo de afuera en la fila de su tabla que dice «lo borrás» o «los borrás», o con «borrá `ruta`».
    private static bool IsDeletedBy(string guide, string relativePath, HashSet<string> repeatedStems) =>
        guide.Split('\n').Any(line =>
        {
            var cells = line.Split('|');
            return (line.StartsWith('|') && cells.Length > 3 && IsNamedIn(cells[1], relativePath, repeatedStems)
                    && Regex.IsMatch(cells[2], @"\b[Ll]os? borrás\b", RegexOptions.CultureInvariant))
                || Regex.Matches(line, @"\b[Bb]orrá `(?<path>[^`]+)`", RegexOptions.CultureInvariant)
                    .Any(match => IsNamedIn(match.Groups["path"].Value, relativePath, repeatedStems));
        });

    private static bool IsNamedIn(string guide, string relativePath, HashSet<string> repeatedStems)
    {
        var stem = Path.GetFileNameWithoutExtension(relativePath);
        return guide.Contains(ProjectRelative(relativePath), StringComparison.Ordinal)
            || (!repeatedStems.Contains(stem) && NamesWord(guide, stem));
    }

    // tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/X.cs -> Api.IntegrationTests/Tenancy/X.cs
    private static string ProjectRelative(string relativePath)
    {
        const string prefix = "ArquitecturaBaseMultitenant.";
        var segments = relativePath.Split('/');
        var project = segments[1].StartsWith(prefix, StringComparison.Ordinal) ? segments[1][prefix.Length..] : segments[1];
        return string.Join('/', segments.Skip(2).Prepend(project));
    }

    private static bool NamesWord(string text, string word) =>
        Regex.IsMatch(text, $@"(?<![A-Za-z0-9_]){Regex.Escape(word)}(?![A-Za-z0-9_])", RegexOptions.CultureInvariant);

    private static string Combine(string directory, string include)
    {
        var segments = directory.Split('/').ToList();
        foreach (var segment in include.Replace('\\', '/').Split('/'))
        {
            if (segment == ".." && segments.Count > 0 && segments[^1] != "..") segments.RemoveAt(segments.Count - 1);
            else if (segment == "..") segments.Add(segment);
            else if (segment is not ("." or "")) segments.Add(segment);
        }

        return string.Join('/', segments);
    }

    private static string GuidePath(string guide) => Path.Combine(SolutionRoot.FullPath, "docs", "guides", guide);

    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace('\\', '/');

    private static SourceFile[] ReadSources(string root) =>
        new[] { "src", "tests", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(path => (Full: path, Relative: Relative(root, path)))
            .Where(file => !file.Relative.Split('/').Any(segment => segment is "bin" or "obj" or "Migrations"))
            .Select(file => SourceFile.Parse(file.Relative, File.ReadAllText(file.Full)))
            .ToArray();

    /// <summary>
    /// Lo que declara un archivo (namespaces y tipos, y cuáles de primer nivel) y lo que usa (nombres con puntos e identificadores),
    /// leído de sus tokens.
    /// </summary>
    private sealed record SourceFile(string RelativePath, IReadOnlySet<string> Declared, IReadOnlySet<string> Names,
        IReadOnlySet<string> Identifiers, IReadOnlySet<string> Types, IReadOnlySet<string> TopLevelTypes)
    {
        public static SourceFile Parse(string relativePath, string text)
        {
            var tokens = SyntaxFactory.ParseTokens(text).ToArray();
            var declared = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var parts = new List<string>();
            var (declaring, afterDot, memberAccess) = (false, false, false);
            foreach (var token in tokens)
            {
                var identifier = token.IsKind(SyntaxKind.IdentifierToken);
                var dot = token.IsKind(SyntaxKind.DotToken);
                if (memberAccess && (identifier || dot)) continue;
                if (identifier && (parts.Count == 0 || afterDot))
                {
                    parts.Add(token.ValueText);
                    afterDot = false;
                    continue;
                }

                if (dot && parts.Count > 0 && !afterDot)
                {
                    afterDot = true;
                    continue;
                }

                Flush();
                // `x?.Domain.Algo` o `this.Domain.Algo` son miembros, no namespaces: se saltean hasta otro token.
                memberAccess = dot;
                declaring = token.IsKind(SyntaxKind.NamespaceKeyword);
                if (identifier) parts.Add(token.ValueText);
            }

            Flush();
            var (types, topLevel) = DeclaredTypes(tokens);
            var identifiers = tokens.Where(token => token.IsKind(SyntaxKind.IdentifierToken)).Select(token => token.ValueText)
                .ToHashSet(StringComparer.Ordinal);
            return new SourceFile(relativePath, declared, names, identifiers, types, topLevel);

            void Flush()
            {
                if (parts.Count > 1 || (declaring && parts.Count == 1))
                {
                    (declaring ? declared : names).Add(string.Join('.', parts));
                }

                parts.Clear();
                afterDot = false;
            }
        }

        /// <summary>Si nombra el grupo de permisos del módulo en el catálogo del núcleo: <c>Permissions.Billing.Read</c>.</summary>
        public bool UsesPermissionGroup(string module) =>
            Names.Select(name => name.Split('.')).Any(parts => parts.Zip(parts.Skip(1))
                .Any(pair => pair.First is "Permissions" or "PlatformPermissions" && pair.Second == module));

        /// <summary>Si usa alguno de los namespaces, con su nombre completo o relativo a un namespace que lo encierra.</summary>
        public bool Uses(IReadOnlySet<string> namespaces, IReadOnlySet<string> segments) =>
            Names.Any(name => Candidates(name, segments).Any(candidate => Prefixes(candidate).Any(namespaces.Contains)));

        // Los tipos que declara (class, struct, interface, enum o record) y los de primer nivel: dentro del namespace, fuera de otro tipo.
        private static (HashSet<string> All, HashSet<string> TopLevel) DeclaredTypes(SyntaxToken[] tokens)
        {
            var all = new HashSet<string>(StringComparer.Ordinal);
            var topLevel = new HashSet<string>(StringComparer.Ordinal);
            var namespaces = new Stack<int>();
            var (depth, namespacePending) = (0, false);
            for (var index = 0; index < tokens.Length; index++)
            {
                var token = tokens[index];
                switch (token.Kind())
                {
                    case SyntaxKind.NamespaceKeyword:
                        namespacePending = true;
                        break;
                    case SyntaxKind.SemicolonToken:
                        namespacePending = false;
                        break;
                    case SyntaxKind.OpenBraceToken:
                        depth++;
                        if (namespacePending) namespaces.Push(depth);
                        namespacePending = false;
                        break;
                    case SyntaxKind.CloseBraceToken:
                        if (namespaces.TryPeek(out var open) && open == depth) namespaces.Pop();
                        depth--;
                        break;
                    case SyntaxKind.ClassKeyword or SyntaxKind.StructKeyword or SyntaxKind.InterfaceKeyword or SyntaxKind.EnumKeyword:
                    case SyntaxKind.IdentifierToken when token.ValueText == "record":
                        if (index + 1 < tokens.Length && tokens[index + 1] is var name && name.IsKind(SyntaxKind.IdentifierToken)
                            && SyntaxFacts.GetContextualKeywordKind(name.ValueText) == SyntaxKind.None)
                        {
                            all.Add(name.ValueText);
                            if (depth == (namespaces.TryPeek(out var level) ? level : 0)) topLevel.Add(name.ValueText);
                        }

                        break;
                }
            }

            return (all, topLevel);
        }

        private IEnumerable<string> Candidates(string name, IReadOnlySet<string> segments)
        {
            yield return name;
            if (!segments.Contains(name[..name.IndexOf('.', StringComparison.Ordinal)])) yield break;
            foreach (var enclosing in Declared.SelectMany(Prefixes).Distinct(StringComparer.Ordinal))
                yield return enclosing + "." + name;
        }

        private static IEnumerable<string> Prefixes(string name)
        {
            for (var end = name.IndexOf('.', StringComparison.Ordinal); end >= 0; end = name.IndexOf('.', end + 1))
                yield return name[..end];
            yield return name;
        }
    }
}
