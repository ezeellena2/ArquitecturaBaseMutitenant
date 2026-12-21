using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Frena un método de producción con demasiados caminos o demasiado largo (<c>docs/rules/capas-y-flujo.md</c>). Los que
/// ya se pasaban al nacer el control están en <c>MethodSizeBaseline.txt</c> con su valor medido, y solo bajan. CA1502
/// queda como tope duro del build; esta complejidad la cuenta el test sobre la sintaxis, porque la de CA1502 no admite
/// una lista de excepciones sin suprimirla en el código.
/// </summary>
public sealed class MethodSizeTests
{
    /// <summary>Uno, más cada <c>if</c>, bucle, <c>case</c>, brazo de <c>switch</c> (menos el <c>_</c> sin guarda),
    /// <c>?:</c>, <c>?.</c>, <c>??</c>, <c>??=</c>, <c>&amp;&amp;</c>, <c>||</c>, <c>and</c> y <c>or</c>.</summary>
    private const int MaximumComplexity = 25;

    /// <summary>Líneas con código: no cuentan las vacías, las de solo comentario ni las de solo atributos.</summary>
    private const int MaximumCodeLines = 60;

    // Los techos de la lista: cuántas entradas tiene y cuánto suman sus valores al 2026-12-13. Solo bajan.
    private const int EntriesCeiling = 164;
    private const int ComplexityCeiling = 3371;
    private const int CodeLinesCeiling = 8819;

    private const string BaselineName = "MethodSizeBaseline.txt";

    private static readonly string BaselinePath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", BaselineName);

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    [Fact]
    public void Production_methods_stay_under_the_limits_or_shrink()
    {
        var failures = Compare(ProductionMethods(), ReadBaseline());

        // Assert.Empty trunca las rutas largas. La salida del test conserva cada ubicación y la corrección indicada.
        for (var index = 0; index < failures.Count; index++)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"Desvío {index + 1} de {failures.Count}. {failures[index]}");
        }

        Assert.Empty(failures);
    }

    [Fact]
    public void Baseline_only_shrinks()
    {
        var baseline = ReadBaseline();

        Assert.True(baseline.Count <= EntriesCeiling,
            $"{BaselineName} tiene {baseline.Count} entradas y su techo es {EntriesCeiling}: la lista solo baja.");
        var complexity = baseline.Values.Sum(entry => entry.Complexity ?? 0);
        Assert.True(complexity <= ComplexityCeiling,
            $"La complejidad de {BaselineName} suma {complexity} y su techo es {ComplexityCeiling}: solo baja.");
        var lines = baseline.Values.Sum(entry => entry.CodeLines ?? 0);
        Assert.True(lines <= CodeLinesCeiling,
            $"Las líneas de {BaselineName} suman {lines} y su techo es {CodeLinesCeiling}: solo bajan.");
    }

    [Theory]
    [InlineData(24, false)]
    [InlineData(25, true)]
    public void A_new_method_with_more_than_25_paths_fails(int branches, bool fails)
    {
        var body = string.Concat(Enumerable.Range(0, branches).Select(index => $"if (input == {index}) input++;\n"));
        var method = Assert.Single(Measure("a.cs", Probe(body)));

        Assert.Equal(branches + 1, method.Complexity);
        Assert.Equal(fails, Compare([method], []).Count == 1);
    }

    [Theory]
    [InlineData(57, false)]
    [InlineData(58, true)]
    public void A_new_method_with_more_than_60_lines_of_code_fails(int statements, bool fails)
    {
        // La firma y las dos llaves son las otras tres líneas; el atributo, el comentario y la línea vacía no cuentan.
        var body = string.Concat(Enumerable.Range(0, statements)
            .Select(index => $"// Paso {index}.\n\ninput += {index};\n"));
        var method = Assert.Single(Measure("a.cs", Probe(body, "[System.Obsolete]\n")));

        Assert.Equal(statements + 3, method.CodeLines);
        Assert.Equal(fails, Compare([method], []).Count == 1);
    }

    [Fact]
    public void A_listed_method_passes_as_long_as_it_does_not_grow_or_shrink()
    {
        var baseline = Baseline("a.cs | Probe.Run(int) | 30 | -");

        Assert.Empty(Compare([Method(30, 10)], baseline));
        Assert.Contains("creció", Assert.Single(Compare([Method(31, 10)], baseline)), StringComparison.Ordinal);
        Assert.Contains("pasó el tope", Assert.Single(Compare([Method(30, 61)], baseline)), StringComparison.Ordinal);
        Assert.Contains("«a.cs | Probe.Run(int) | 28 | -»", Assert.Single(Compare([Method(28, 10)], baseline)),
            StringComparison.Ordinal);
        Assert.Contains("borrá su línea", Assert.Single(Compare([Method(25, 10)], baseline)), StringComparison.Ordinal);
        Assert.Contains("borrá su línea", Assert.Single(Compare([], baseline)), StringComparison.Ordinal);
    }

    [Fact]
    public void A_listed_method_cannot_grow_by_one_line_even_if_its_complexity_is_unchanged()
    {
        var baseline = Baseline("a.cs | Probe.Run(int) | - | 61");

        Assert.Empty(Compare([Method(1, 61)], baseline));
        Assert.Contains("creció: 61 → 62", Assert.Single(Compare([Method(1, 62)], baseline)), StringComparison.Ordinal);
    }

    [Fact]
    public void Complexity_counts_each_way_of_branching()
    {
        const string Body = """
            for (var i = 0; i < input; i++) { }
            foreach (var digit in "12") { }
            foreach (var (left, right) in new[] { (1, 2) }) { }
            while (input > 9) { input--; }
            do { input--; } while (input > 9);
            switch (input) { case 1: break; case > 2 and < 5 or 8: break; default: break; }
            var text = input switch { 1 => "a", _ => null };
            text ??= "b";
            var length = text?.Length ?? (input > 0 && input < 9 || input == 20 ? 1 : 2);
            var sign = input switch { _ when input > 3 => 1, _ => 0 };
            """;

        // 1 + for, dos foreach, while, do, dos case, and, or, un brazo, ??=, ?., ??, &&, ||, ?: y el brazo con guarda.
        Assert.Equal(18, Assert.Single(Measure("a.cs", Probe(Body))).Complexity);
    }

    [Fact]
    public void Detector_measures_local_functions_properties_and_top_level_statements()
    {
        const string Source = """
            var total = args.Length > 0 ? 1 : 0;

            public class Probe<T>
            {
                static Probe() { }

                private static readonly System.Func<int> Field = () => { int Twice(int value) => value * 2; return Twice(1); };

                public System.Func<int> Factory { get; } = () => { int Once() => 1; return Once(); };

                public int Value => 1;

                public int this[int index] { get => index; }

                public void Run(string name)
                {
                    int Twice(int value) => value * 2;
                }

                public void Run(int value) { }
            }
            """;

        var members = Measure("a.cs", Source).Select(method => method.Member).Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "<top-level>", "Probe<1>..cctor()", "Probe<1>.Factory/Once()", "Probe<1>.Field/Twice(int)", "Probe<1>.Run(int)",
                "Probe<1>.Run(string)", "Probe<1>.Run(string)/Twice(int)", "Probe<1>.Value.get", "Probe<1>.this[int].get",
            ],
            members);
    }

    private static List<string> Compare(IReadOnlyCollection<MeasuredMethod> methods,
        Dictionary<(string Path, string Member), Allowed> baseline)
    {
        var failures = new List<string>();
        var found = new HashSet<(string, string)>();

        foreach (var method in methods.OrderBy(method => method.Path, StringComparer.Ordinal).ThenBy(method => method.Line))
        {
            var key = (method.Path, method.Member);
            found.Add(key);
            var where = $"{method.Path}:{method.Line} {method.Member}";
            var measured = $"complejidad {method.Complexity}, {method.CodeLines} líneas";
            var over = method.Complexity > MaximumComplexity || method.CodeLines > MaximumCodeLines;
            if (!baseline.TryGetValue(key, out var allowed))
            {
                if (over)
                {
                    failures.Add($"Método nuevo arriba del tope ({MaximumComplexity} de complejidad, {MaximumCodeLines} líneas): "
                        + $"{where} ({measured}). Partilo en métodos más chicos; no se suma a {BaselineName}.");
                }

                continue;
            }

            var grown = false;
            var shrunk = false;
            foreach (var (name, actual, listed, limit) in new[]
            {
                ("La complejidad", method.Complexity, allowed.Complexity, MaximumComplexity),
                ("El largo", method.CodeLines, allowed.CodeLines, MaximumCodeLines),
            })
            {
                if (actual > (listed ?? limit))
                {
                    grown = true;
                    failures.Add($"{name} de {where} {(listed is null ? "pasó el tope" : "creció")}: "
                        + $"{listed ?? limit} → {actual}. Dividí el método sin ampliar {BaselineName}.");
                }
                else if (listed is not null && actual < listed)
                {
                    shrunk = true;
                }
            }

            if (!over)
            {
                failures.Add($"{where} ya no pasa ningún tope ({measured}): borrá su línea de {BaselineName}.");
            }
            else if (shrunk && !grown)
            {
                failures.Add($"Bajó {where}: dejá la línea de {BaselineName} en «{BaselineLine(method)}».");
            }
        }

        failures.AddRange(baseline.Keys.Where(key => !found.Contains(key))
            .Select(key => $"Ya no está {key.Member} en {key.Path}: borrá su línea de {BaselineName}, o cambiá la línea si solo "
                + "lo moviste o renombraste."));

        return failures;
    }

    /// <summary>La línea de la lista: el valor de lo que pasa el tope, y un guion en lo que no.</summary>
    private static string BaselineLine(MeasuredMethod method) =>
        string.Join(" | ", method.Path, method.Member,
            method.Complexity > MaximumComplexity ? method.Complexity.ToString(CultureInfo.InvariantCulture) : "-",
            method.CodeLines > MaximumCodeLines ? method.CodeLines.ToString(CultureInfo.InvariantCulture) : "-");

    private static Dictionary<(string Path, string Member), Allowed> ReadBaseline() => Baseline(File.ReadAllLines(BaselinePath));

    private static Dictionary<(string Path, string Member), Allowed> Baseline(params string[] lines) =>
        lines.Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            // El nombre puede traer «|» solo si es un operador: se cuentan las columnas desde las dos puntas.
            .Select(line => line.Split(" | "))
            .ToDictionary(parts => (parts[0], string.Join(" | ", parts[1..^2])),
                parts => new Allowed(Value(parts[^2]), Value(parts[^1])));

    private static int? Value(string text) =>
        text == "-" ? null : int.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);

    /// <summary>Los métodos escritos a mano de <c>src/</c> y <c>tools/</c>: las migraciones las genera EF.</summary>
    private static List<MeasuredMethod> ProductionMethods()
    {
        var root = SolutionRoot.FullPath;
        return new[] { "src", "tools" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(segment => segment is "bin" or "obj" or "Migrations"))
            .Order(StringComparer.Ordinal)
            .Select(path => (Path: path, Text: File.ReadAllText(Path.Combine(root, path))))
            .Where(source => !source.Text.Contains("<auto-generated", StringComparison.Ordinal))
            .SelectMany(source => Measure(source.Path, source.Text))
            .ToList();
    }

    /// <summary>
    /// Mide cada miembro con cuerpo y cada función local; las lambdas y las funciones locales cuentan además dentro del
    /// método que las contiene. Las instrucciones de nivel superior de un archivo son un solo método.
    /// </summary>
    private static List<MeasuredMethod> Measure(string path, string text)
    {
        var tree = CSharpSyntaxTree.ParseText(text, ParseOptions, path);
        var lines = tree.GetText().Lines;
        var root = tree.GetRoot();
        var methods = new List<MeasuredMethod>();
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);

        void Add(string member, IReadOnlyCollection<SyntaxNode> nodes)
        {
            // Dos miembros con la misma firma en un archivo (tipos parciales o anidados repetidos) se numeran en orden.
            seen[member] = seen.GetValueOrDefault(member) + 1;
            var name = seen[member] == 1 ? member : $"{member}#{seen[member]}";
            var codeLines = new HashSet<int>();
            foreach (var token in nodes.SelectMany(node => node.DescendantTokens()))
            {
                if (token.Parent?.FirstAncestorOrSelf<AttributeListSyntax>() is not null)
                {
                    continue;
                }

                var last = lines.GetLineFromPosition(token.Span.End).LineNumber;
                for (var line = lines.GetLineFromPosition(token.SpanStart).LineNumber; line <= last; line++)
                {
                    codeLines.Add(line);
                }
            }

            var complexity = 1 + nodes.SelectMany(node => node.DescendantNodes()).Count(Branches);
            methods.Add(new MeasuredMethod(path, name, codeLines.Min() + 1, complexity, codeLines.Count));
        }

        var topLevel = root.ChildNodes().OfType<GlobalStatementSyntax>().ToArray();
        if (topLevel.Length > 0)
        {
            Add("<top-level>", topLevel);
        }

        foreach (var node in root.DescendantNodes())
        {
            if (HasBody(node))
            {
                Add(MemberName(node), [node]);
            }
        }

        return methods;
    }

    private static bool HasBody(SyntaxNode node) => node switch
    {
        BaseMethodDeclarationSyntax method => method.Body is not null || method.ExpressionBody is not null,
        LocalFunctionStatementSyntax => true,
        AccessorDeclarationSyntax accessor => accessor.Body is not null || accessor.ExpressionBody is not null,
        PropertyDeclarationSyntax property => property.ExpressionBody is not null,
        IndexerDeclarationSyntax indexer => indexer.ExpressionBody is not null,
        _ => false,
    };

    private static bool Branches(SyntaxNode node) => node switch
    {
        IfStatementSyntax or ForStatementSyntax or CommonForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax
            or CaseSwitchLabelSyntax or CasePatternSwitchLabelSyntax or ConditionalExpressionSyntax
            or ConditionalAccessExpressionSyntax => true,
        SwitchExpressionArmSyntax arm => arm.Pattern is not DiscardPatternSyntax || arm.WhenClause is not null,
        _ => node.Kind() is SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression or SyntaxKind.CoalesceExpression
            or SyntaxKind.CoalesceAssignmentExpression or SyntaxKind.AndPattern or SyntaxKind.OrPattern,
    };

    /// <summary>El tipo, el miembro y los tipos de sus parámetros: así dos sobrecargas no comparten línea.</summary>
    private static string MemberName(SyntaxNode node)
    {
        if (node is LocalFunctionStatementSyntax local)
        {
            return $"{OwnerName(local)}/{local.Identifier.Text}({Parameters(local.ParameterList)})";
        }

        var types = TypeNames(node.Ancestors());
        var member = node switch
        {
            MethodDeclarationSyntax method => $"{method.ExplicitInterfaceSpecifier}{method.Identifier.Text}"
                + $"{Arity(method.TypeParameterList)}({Parameters(method.ParameterList)})",
            ConstructorDeclarationSyntax constructor => (constructor.Modifiers.Any(SyntaxKind.StaticKeyword) ? ".cctor" : ".ctor")
                + $"({Parameters(constructor.ParameterList)})",
            DestructorDeclarationSyntax => ".finalize()",
            OperatorDeclarationSyntax op => $"operator {op.OperatorToken.Text}({Parameters(op.ParameterList)})",
            ConversionOperatorDeclarationSyntax conversion => $"operator {conversion.Type}({Parameters(conversion.ParameterList)})",
            PropertyDeclarationSyntax or IndexerDeclarationSyntax => $"{PropertyName(node)}.get",
            AccessorDeclarationSyntax accessor => $"{PropertyName(accessor.Parent!.Parent!)}.{accessor.Keyword.Text}",
            _ => node.Kind().ToString(),
        };

        return $"{types}.{member}";
    }

    /// <summary>De quién es una función local: la de una lambda en un inicializador es del campo o de la propiedad.</summary>
    private static string OwnerName(LocalFunctionStatementSyntax local)
    {
        var owner = local.Ancestors().First(node => node is MemberDeclarationSyntax || HasBody(node));
        return owner switch
        {
            GlobalStatementSyntax => "<top-level>",
            BaseFieldDeclarationSyntax field => $"{TypeNames(field.Ancestors())}."
                + field.Declaration.Variables.First(variable => variable.Span.Contains(local.Span)).Identifier.Text,
            _ when HasBody(owner) => MemberName(owner),
            PropertyDeclarationSyntax => $"{TypeNames(owner.Ancestors())}.{PropertyName(owner)}",
            _ => TypeNames(owner.AncestorsAndSelf()),
        };
    }

    private static string TypeNames(IEnumerable<SyntaxNode> nodes) =>
        string.Join('.', nodes.OfType<BaseTypeDeclarationSyntax>().Reverse().Select(TypeName));

    private static string TypeName(BaseTypeDeclarationSyntax type) =>
        type.Identifier.Text + Arity((type as TypeDeclarationSyntax)?.TypeParameterList);

    private static string PropertyName(SyntaxNode node) => node switch
    {
        PropertyDeclarationSyntax property => $"{property.ExplicitInterfaceSpecifier}{property.Identifier.Text}",
        IndexerDeclarationSyntax indexer => $"this[{Parameters(indexer.ParameterList)}]",
        EventDeclarationSyntax declaration => declaration.Identifier.Text,
        _ => node.Kind().ToString(),
    };

    private static string Arity(TypeParameterListSyntax? list) => list is null ? "" : $"<{list.Parameters.Count}>";

    private static string Parameters(BaseParameterListSyntax list) =>
        string.Join(", ", list.Parameters.Select(parameter => parameter.Type?.ToString()));

    private static string Probe(string body, string attributes = "") =>
        $"public class Probe\n{{\n{attributes}public void Run(int input)\n{{\n{body}\n}}\n}}\n";

    private static MeasuredMethod Method(int complexity, int codeLines) =>
        new("a.cs", "Probe.Run(int)", 1, complexity, codeLines);

    private sealed record MeasuredMethod(string Path, string Member, int Line, int Complexity, int CodeLines);

    private sealed record Allowed(int? Complexity, int? CodeLines);
}
