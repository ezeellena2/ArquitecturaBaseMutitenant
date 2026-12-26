using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Frena un archivo de producción que no dice arriba para qué existe (<c>docs/rules/capas-y-flujo.md</c>): quien lo abre
/// tiene que entenderlo sin leerlo entero. Los que ya estaban así al nacer el control están en
/// <c>FileSummaryBaseline.txt</c>, que solo baja.
/// </summary>
public sealed partial class FileSummaryTests
{
    // El techo de la lista: cuántos archivos tenía el día que nació el control. Solo baja.
    private const int FilesCeiling = 1581;

    // Con menos palabras, un resumen repite el nombre de la clase.
    private const int MinimumWords = 5;

    private const string BaselineName = "FileSummaryBaseline.txt";

    private static readonly string BaselinePath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", BaselineName);

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    [Fact]
    public void Every_file_says_at_the_top_what_it_is_for()
    {
        var failures = Compare(ProductionFiles(), ReadBaseline());

        // Assert.Empty corta las listas largas: la salida del test las muestra enteras.
        foreach (var failure in failures)
        {
            TestContext.Current.TestOutputHelper?.WriteLine(failure);
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Baseline_only_shrinks()
    {
        var total = ReadBaseline().Count;

        Assert.True(total <= FilesCeiling, $"{BaselineName} tiene {total} archivos y su techo es {FilesCeiling}: solo baja.");
    }

    [Theory]
    [InlineData("public sealed class Probe;", "Probe")]
    [InlineData("// Nadie da lo que no tiene en la organización.\npublic sealed class Probe;", "Probe")]
    [InlineData("/// <summary>Política de delegación.</summary>\npublic sealed class Probe;", "Probe")]
    [InlineData("/// <inheritdoc cref=\"IProbe\" />\npublic sealed class Probe;", "Probe")]
    [InlineData("/// <remarks>Nadie da lo que no tiene en la organización.</remarks>\npublic sealed class Probe;", "Probe")]
    [InlineData("public interface IProbe;", "IProbe")]
    [InlineData("public enum Probe { One }", "Probe")]
    [InlineData("public delegate void Probe();", "Probe")]
    public void A_file_without_a_real_summary_fails(string source, string type)
    {
        Assert.Equal([type], TypesWithoutSummary($"using System;\n\nnamespace A;\n\n{source}\n"));
    }

    [Theory]
    [InlineData("/// <summary>Nadie da lo que no tiene en la organización.</summary>\n[Serializable]\npublic sealed class Probe;")]
    [InlineData("/// <summary>\n/// Nadie da lo que no tiene:\n/// <see cref=\"IProbe\" /> decide.\n/// </summary>\npublic static partial class Probe;")]
    [InlineData("[assembly: CLSCompliant(false)]")]
    public void A_file_with_a_summary_or_without_types_passes(string source)
    {
        Assert.Empty(TypesWithoutSummary($"using System;\n\n{source}\n"));
    }

    [Fact]
    public void The_first_type_and_every_class_need_a_summary_but_small_companions_do_not()
    {
        const string Summary = "/// <summary>Nadie da lo que no tiene en la organización.</summary>\n";
        const string Companions = "public sealed record Row(int Id);\npublic enum State { On }\n";

        Assert.Empty(TypesWithoutSummary($"{Summary}public interface IProbe;\n{Companions}"));
        Assert.Equal(["Row"], TypesWithoutSummary($"{Companions}{Summary}public sealed class Probe;\n"));
        Assert.Equal(["Probe"], TypesWithoutSummary($"{Summary}public interface IProbe;\npublic sealed class Probe;\n"));
        Assert.Empty(TypesWithoutSummary($"{Summary}public sealed class Probe {{ private sealed class Nested; }}\n"));
    }

    [Fact]
    public void A_listed_file_passes_until_it_gets_its_summary_or_leaves()
    {
        HashSet<string> baseline = ["a.cs"];

        Assert.Empty(Compare([("a.cs", ["Probe"])], baseline));
        Assert.Contains("Probe", Assert.Single(Compare([("b.cs", ["Probe"])], [])), StringComparison.Ordinal);
        Assert.Contains("borrá su línea", Assert.Single(Compare([("a.cs", [])], baseline)), StringComparison.Ordinal);
        Assert.Contains("borrá su línea", Assert.Single(Compare([], baseline)), StringComparison.Ordinal);
    }

    private static List<string> Compare(IReadOnlyCollection<(string Path, string[] Types)> files, HashSet<string> baseline)
    {
        var failures = files.Where(file => file.Types.Length > 0 && !baseline.Contains(file.Path))
            .Select(file => $"{file.Path} no dice para qué existe: escribí el /// <summary> de {string.Join(", ", file.Types)}, "
                + $"en una o dos líneas y con el porqué (docs/rules/capas-y-flujo.md). No se suma a {BaselineName}.")
            .ToList();
        var complete = files.Where(file => file.Types.Length == 0).Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        var present = files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        failures.AddRange(baseline.Where(path => complete.Contains(path) || !present.Contains(path))
            .Order(StringComparer.Ordinal)
            .Select(path => $"{path} {(present.Contains(path) ? "ya dice para qué existe" : "ya no está")}: borrá su línea de "
                + $"{BaselineName}."));
        return failures;
    }

    /// <summary>El tipo que abre el archivo y cada clase, sin los anidados: los acompañantes chicos no lo necesitan.</summary>
    private static string[] TypesWithoutSummary(string text) =>
        CSharpSyntaxTree.ParseText(text, ParseOptions).GetRoot()
            .DescendantNodes(node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<MemberDeclarationSyntax>()
            .Where(member => member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax)
            .Where((type, index) => index == 0 || type is ClassDeclarationSyntax)
            .Where(type => !HasSummary(type))
            .Select(type => type is DelegateDeclarationSyntax declared
                ? declared.Identifier.Text
                : ((BaseTypeDeclarationSyntax)type).Identifier.Text)
            .ToArray();

    private static bool HasSummary(MemberDeclarationSyntax type) =>
        type.GetLeadingTrivia().Select(trivia => trivia.GetStructure()).OfType<DocumentationCommentTriviaSyntax>()
            .SelectMany(comment => comment.Content.OfType<XmlElementSyntax>())
            .Where(element => element.StartTag.Name.LocalName.Text == "summary")
            .Any(element => element.DescendantTokens().Where(token => token.IsKind(SyntaxKind.XmlTextLiteralToken))
                .Sum(token => Word().Count(token.Text)) >= MinimumWords);

    /// <summary>Los archivos escritos a mano de <c>src/</c> y <c>tools/</c>: las migraciones las genera EF.</summary>
    private static List<(string Path, string[] Types)> ProductionFiles()
    {
        var root = SolutionRoot.FullPath;
        return new[] { "src", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(segment => segment is "bin" or "obj" or "Migrations"))
            .Order(StringComparer.Ordinal)
            .Select(path => (Path: path, Text: File.ReadAllText(Path.Combine(root, path))))
            .Where(source => !source.Text.Contains("<auto-generated", StringComparison.Ordinal))
            .Select(source => (source.Path, TypesWithoutSummary(source.Text)))
            .ToList();
    }

    /// <summary>Una ruta por línea.</summary>
    private static HashSet<string> ReadBaseline() =>
        File.ReadAllLines(BaselinePath).Where(line => line.Length > 0 && !line.StartsWith('#')).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
