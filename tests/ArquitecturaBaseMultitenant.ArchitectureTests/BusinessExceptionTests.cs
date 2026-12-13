using System.Globalization;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Frena una excepción nueva en un servicio, porque una regla de negocio devuelve <c>Result</c> y no lanza
/// (<c>docs/rules/result-y-errores.md</c>). Se reconocen el invariante declarado (<c>throw Invariant.Broken(…)</c>), el
/// conflicto de versión (<c>ConcurrencyConflictException</c>, que responde 409), el brazo por descarte de un
/// <c>switch</c> y el relanzamiento. Lo que ya lanzaba al nacer el control está en <c>BusinessExceptionBaseline.txt</c>,
/// con la cantidad de cada archivo, y solo baja.
/// </summary>
public sealed class BusinessExceptionTests
{
    // Los techos de la lista: cuántos archivos tiene y cuánto suman al 2026-12-13. Solo bajan.
    private const int FilesCeiling = 147;
    private const int ThrowsCeiling = 251;

    private const string BaselineName = "BusinessExceptionBaseline.txt";

    private static readonly string BaselinePath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", BaselineName);

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    [Fact]
    public void Services_only_throw_for_declared_invariants()
    {
        var failures = Compare(ServiceThrows(), ReadBaseline());

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Baseline_only_shrinks()
    {
        var baseline = ReadBaseline();

        Assert.True(baseline.Count <= FilesCeiling,
            $"{BaselineName} tiene {baseline.Count} archivos y su techo es {FilesCeiling}: la lista solo baja.");
        Assert.True(baseline.Values.Sum() <= ThrowsCeiling,
            $"{BaselineName} suma {baseline.Values.Sum()} y su techo es {ThrowsCeiling}: solo baja.");
    }

    [Theory]
    [InlineData("""if (found.Count > 5) throw new InvalidOperationException("Quota reached.");""")]
    [InlineData("""_ = found ?? throw new ArgumentException("Not found.");""")]
    [InlineData("""ArgumentOutOfRangeException.ThrowIfGreaterThan(found.Count, 5);""")]
    [InlineData("""switch (request.Kind) { case 1: { throw new InvalidOperationException(); } }""")]
    [InlineData("""switch (request.Kind) { default: { if (found is null) throw new InvalidOperationException(); break; } }""")]
    [InlineData("""var total = found.Count switch { 0 => throw new InvalidOperationException("Empty."), _ => 1 };""")]
    [InlineData("""var total = found.Count switch { 0 => 0, _ when found.Count > 5 => throw new InvalidOperationException("Quota."), _ => 1 };""")]
    [InlineData("""switch (request.Kind) { case 1: default: throw new InvalidOperationException(); }""")]
    public void A_new_exception_after_reading_the_request_fails(string statement)
    {
        var found = Count(Probe($"var found = await repository.ListAsync(request.Id, ct);\n{statement}"));

        var failure = Assert.Single(Compare(new() { ["a.cs"] = found }, []));
        Assert.Contains("«a.cs | 1»", failure, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""_ = request ?? throw Invariant.Broken("A request is required.");""")]
    [InlineData("""if (request.Version != 1) throw new ConcurrencyConflictException();""")]
    [InlineData("""var name = request.Kind switch { 1 => "one", _ => throw new ArgumentOutOfRangeException() };""")]
    [InlineData("""switch (request.Kind) { case 1: break; default: throw new InvalidOperationException(); }""")]
    [InlineData("""switch (request.Kind) { case 1: break; default: { throw new InvalidOperationException(); } }""")]
    [InlineData("""try { } catch { throw; }""")]
    [InlineData("""ArgumentNullException.ThrowIfNull(request);""")]
    public void The_recognized_guards_are_not_counted(string statement) => Assert.Equal(0, Count(Probe(statement)));

    [Fact]
    public void A_listed_file_passes_only_with_its_exact_count()
    {
        var baseline = new Dictionary<string, int> { ["a.cs"] = 2 };

        Assert.Empty(Compare(new() { ["a.cs"] = 2 }, baseline));
        Assert.Contains("creció", Assert.Single(Compare(new() { ["a.cs"] = 3 }, baseline)), StringComparison.Ordinal);
        Assert.Contains("«a.cs | 1»", Assert.Single(Compare(new() { ["a.cs"] = 1 }, baseline)), StringComparison.Ordinal);
        Assert.Contains("borrá su línea", Assert.Single(Compare([], baseline)), StringComparison.Ordinal);
    }

    private static List<string> Compare(Dictionary<string, int> found, Dictionary<string, int> baseline)
    {
        var failures = new List<string>();
        foreach (var (path, count) in found.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (!baseline.TryGetValue(path, out var allowed))
            {
                failures.Add($"«{path} | {count}»: un servicio nuevo lanza. Una regla de negocio devuelve Result; si es un "
                    + $"bug que no puede pasar, usá «throw Invariant.Broken(…)». No se suma a {BaselineName}.");
            }
            else if (count > allowed)
            {
                failures.Add($"{path} creció de {allowed} a {count} excepciones. Una regla de negocio devuelve Result; un "
                    + "invariante se escribe «throw Invariant.Broken(…)». La lista no se agranda.");
            }
            else if (count < allowed)
            {
                failures.Add($"Bajó {path}: dejá su línea de {BaselineName} en «{path} | {count}».");
            }
        }

        failures.AddRange(baseline.Keys.Where(path => !found.ContainsKey(path))
            .Select(path => $"{path} ya no lanza o no está: borrá su línea de {BaselineName}."));

        return failures;
    }

    /// <summary>Los archivos de las carpetas <c>Services</c> de Application, del núcleo y de los módulos.</summary>
    private static Dictionary<string, int> ServiceThrows()
    {
        var root = SolutionRoot.FullPath;
        var application = Path.Combine(root, "src", "ArquitecturaBaseMultitenant.Application");
        return Directory.EnumerateFiles(application, "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(path => path.Split('/') is var parts && parts.Contains("Services") && !parts.Contains("Interfaces")
                && !parts.Contains("bin") && !parts.Contains("obj"))
            .Select(path => (Path: path, Count: Count(File.ReadAllText(Path.Combine(root, path)))))
            .Where(source => source.Count > 0)
            .ToDictionary(source => source.Path, source => source.Count, StringComparer.Ordinal);
    }

    private static int Count(string text)
    {
        var root = CSharpSyntaxTree.ParseText(text, ParseOptions).GetRoot();
        var thrown = root.DescendantNodes().Count(node => node switch
        {
            ThrowStatementSyntax statement => statement.Expression is not null && !IsDiscard(statement)
                && !IsRecognized(statement.Expression),
            ThrowExpressionSyntax expression => !IsDiscard(expression) && !IsRecognized(expression.Expression),
            _ => false,
        });

        // Una guarda de rango de la BCL también corta: «no más de 5» es una regla disfrazada.
        return thrown + root.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(call =>
            call.Expression.ToString().StartsWith("ArgumentOutOfRangeException.ThrowIf", StringComparison.Ordinal));
    }

    private static bool IsRecognized(ExpressionSyntax thrown) => thrown switch
    {
        InvocationExpressionSyntax call => call.Expression.ToString() == "Invariant.Broken",
        ObjectCreationExpressionSyntax creation => creation.Type.ToString() == "ConcurrencyConflictException",
        _ => false,
    };

    /// <summary>El <c>_ =&gt;</c> de un <c>switch</c> o su <c>default:</c>: ahí no llega ningún valor previsto.</summary>
    private static bool IsDiscard(Microsoft.CodeAnalysis.SyntaxNode thrown) =>
        thrown.Parent is SwitchExpressionArmSyntax { Pattern: DiscardPatternSyntax, WhenClause: null }
        || thrown.Parent is SwitchSectionSyntax section && IsDefault(section)
        // `default: { throw …; }`: las llaves que son todo el cuerpo de la sección no cambian nada.
        || thrown.Parent is BlockSyntax { Parent: SwitchSectionSyntax { Statements.Count: 1 } braced } && IsDefault(braced);

    private static bool IsDefault(SwitchSectionSyntax section) =>
        section.Labels.All(label => label is DefaultSwitchLabelSyntax);

    private static Dictionary<string, int> ReadBaseline() =>
        File.ReadAllLines(BaselinePath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(" | "))
            .ToDictionary(parts => parts[0], parts => int.Parse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture),
                StringComparer.Ordinal);

    private static string Probe(string body) =>
        $"internal sealed class Probe\n{{\npublic async Task RunAsync(Request request, CancellationToken ct)\n{{\n{body}\n}}\n}}\n";
}
