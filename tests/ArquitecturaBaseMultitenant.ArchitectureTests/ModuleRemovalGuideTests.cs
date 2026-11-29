using System.Text.RegularExpressions;
using System.Xml.Linq;
using ArquitecturaBaseMultitenant.ArchitectureTests.Support;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-58: la guía de retiro de un módulo nombra lo que queda y deja de compilar cuando se lo quita. Con el módulo se van sus
/// carpetas (<c>Modules/&lt;M&gt;</c> de cada proyecto, <c>Domain/&lt;M&gt;</c>, <c>Domain.UnitTests/&lt;M&gt;</c> y las de
/// <c>TestFeatures</c> que empiezan con su nombre), y con ellas los namespaces que solo declaran ellas. Un archivo de
/// <c>tests</c> o de <c>tools</c> que queda afuera y usa uno de esos namespaces o el grupo de permisos del módulo
/// (<c>Permissions.&lt;M&gt;</c> o <c>PlatformPermissions.&lt;M&gt;</c>, que la receta saca del catálogo), o un ítem de un
/// <c>.csproj</c> con la ruta literal de un archivo de esas carpetas, rompe el build: la guía lo tiene que nombrar. Los módulos salen de
/// <see cref="InstalledModules"/>, y los usos, de los tokens de Roslyn: un comentario o un texto no cuentan.
/// </summary>
public sealed class ModuleRemovalGuideTests
{
    // La guía de retiro de cada módulo, en docs/guides. Un módulo instalado sin su fila falla.
    private static readonly Dictionary<string, string> Guides = new(StringComparer.Ordinal)
    {
        ["Assistant"] = "quitar-asistente.md",
        ["Forms"] = "quitar-formularios.md",
        ["WhatsApp"] = "quitar-whatsapp.md",
    };

    // Formularios se declara quitable (docs/features/formularios.md) y todavía no tiene su guía: hasta que exista no se le
    // piden sus cruces. Cuando se escriba, sale de acá y esta guarda le pide nombrarlos.
    private static readonly HashSet<string> PendingGuides = new(StringComparer.Ordinal) { "Forms" };

    private static readonly Lazy<SourceFile[]> Sources = new(() => ReadSources(SolutionRoot.FullPath));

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
    public void Test_and_tool_files_that_use_a_module_from_outside_its_folders_are_named_in_its_removal_guide()
    {
        var modules = InstalledModules.Names;
        var issues = GuidedModules(modules)
            .SelectMany(entry => UnnamedCrossReferences(Sources.Value, entry.Module, modules, entry.Text)
                .Select(path => $"{entry.Guide}: {path}"))
            .ToList();

        Assert.True(issues.Count == 0, "Usan un namespace del módulo desde afuera de sus carpetas y su guía de retiro no los nombra:"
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
                + " { const string Name = \"ArquitecturaBaseMultitenant.Domain.Billing.Invoice\"; string Raw = $\"{Name} ArquitecturaBaseMultitenant.Domain.Billing\";"
                + " object Member => this.Domain.Billing; }"),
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

    // Los namespaces que solo declaran las carpetas del módulo desaparecen con él; un archivo de tests o de tools que queda
    // afuera y usa uno lo tiene que nombrar la guía, por su ruta dentro del proyecto o, si es único, por su nombre.
    private static List<string> UnnamedCrossReferences(IReadOnlyCollection<SourceFile> files, string module,
        IReadOnlyCollection<string> modules, string guide)
    {
        var owned = files.Where(file => OwnerOf(file.RelativePath, modules) == module).SelectMany(file => file.Declared)
            .ToHashSet(StringComparer.Ordinal);
        owned.ExceptWith(files.Where(file => OwnerOf(file.RelativePath, modules) != module).SelectMany(file => file.Declared));
        var segments = owned.SelectMany(name => name.Split('.')).ToHashSet(StringComparer.Ordinal);
        var repeatedStems = files.GroupBy(file => Path.GetFileNameWithoutExtension(file.RelativePath), StringComparer.Ordinal)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet(StringComparer.Ordinal);

        return files
            .Where(file => file.RelativePath.StartsWith("tests/", StringComparison.Ordinal)
                || file.RelativePath.StartsWith("tools/", StringComparison.Ordinal))
            .Where(file => OwnerOf(file.RelativePath, modules) != module
                && (file.Uses(owned, segments) || file.UsesPermissionGroup(module)))
            .Where(file => !IsNamedIn(guide, file.RelativePath, repeatedStems))
            .Select(file => file.RelativePath)
            .Order(StringComparer.Ordinal)
            .ToList();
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

    /// <summary>Los namespaces que declara un archivo y los nombres con puntos que usa, leídos de sus tokens.</summary>
    private sealed record SourceFile(string RelativePath, IReadOnlySet<string> Declared, IReadOnlySet<string> Names)
    {
        public static SourceFile Parse(string relativePath, string text)
        {
            var declared = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.Ordinal);
            var parts = new List<string>();
            var (declaring, afterDot, memberAccess) = (false, false, false);
            foreach (var token in SyntaxFactory.ParseTokens(text))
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
            return new SourceFile(relativePath, declared, names);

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
