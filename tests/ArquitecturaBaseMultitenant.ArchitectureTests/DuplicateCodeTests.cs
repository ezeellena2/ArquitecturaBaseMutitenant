using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// Busca código de producción copiado: la misma secuencia de tokens de C# en dos lugares de <c>src/</c>, sin contar
/// espacios, comentarios, usings, atributos ni el namespace. Las copias que ya estaban al nacer el detector están en
/// <c>DuplicateCodeBaseline.txt</c>, que solo baja (<c>docs/rules/duplicacion.md</c>).
/// </summary>
public sealed class DuplicateCodeTests
{
    /// <summary>Tokens seguidos iguales desde los que un bloque cuenta como copia: unas diez líneas de C#.</summary>
    private const int MinimumTokens = 100;

    /// <summary>
    /// El techo de la línea base. Nació en 4687 tokens (30 pares, 2026-11-29) y baja a la suma nueva en el mismo commit
    /// que saca una copia. Nunca sube.
    /// </summary>
    private const int BaselineCeiling = 3925;

    private const ulong HashBase = 1_000_003;

    private const string BaselineName = "DuplicateCodeBaseline.txt";

    private static readonly string BaselinePath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", BaselineName);

    private static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Preview);

    [Fact]
    public void Production_code_has_no_copied_blocks_outside_the_baseline()
    {
        // Una copia nueva se saca a una pieza compartida; la línea base no se agranda. Si una copia de la línea base
        // bajó o desapareció, el número se actualiza en el mismo commit, para que no quede lugar para otra.
        var actual = FindCopiedBlocks(ProductionSources(), MinimumTokens)
            .GroupBy(block => FilePair.Of(block.First.Path, block.Second.Path))
            .ToDictionary(group => group.Key, group => group.ToArray());
        var baseline = ReadBaseline();
        var failures = new List<string>();

        foreach (var (pair, blocks) in actual.OrderBy(entry => entry.Key.ToString(), StringComparer.Ordinal))
        {
            var tokens = blocks.Sum(block => block.Tokens);
            var where = string.Join("; ", blocks.Select(block => block.Describe()));
            if (!baseline.TryGetValue(pair, out var allowed))
            {
                failures.Add($"Copia nueva entre {pair} ({tokens} tokens): {where}. Sacala a una pieza compartida "
                    + "(docs/rules/duplicacion.md); no se suma a la línea base.");
            }
            else if (tokens > allowed)
            {
                failures.Add($"Creció la copia entre {pair}: {allowed} → {tokens} tokens: {where}.");
            }
            else if (tokens < allowed)
            {
                failures.Add($"Bajó la copia entre {pair}: dejá la línea de {BaselineName} en «{pair.BaselineLine(tokens)}».");
            }
        }

        failures.AddRange(baseline.Keys.Where(pair => !actual.ContainsKey(pair))
            .Select(pair => $"Ya no hay copia entre {pair}: borrá su línea de {BaselineName}, o cambiá su ruta si solo "
                + "moviste o renombraste el archivo."));

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void Baseline_only_shrinks()
    {
        var total = ReadBaseline().Values.Sum();
        Assert.True(total <= BaselineCeiling,
            $"{BaselineName} suma {total} tokens y su techo es {BaselineCeiling}: la línea base solo baja.");
    }

    [Fact]
    public void Detector_finds_a_copy_despite_spacing_and_comments()
    {
        var table = NewTokenTable();
        var statements = MinimumTokens / 7 + 5;
        var original = Tokenize("a.cs", ProbeClass("One", Statements(statements, "\n")), table);
        var copy = Tokenize("b.cs", "// Otro archivo.\n" + ProbeClass("Two", Statements(statements, " /* nota */ ")), table);

        var block = Assert.Single(FindCopiedBlocks([original, copy], MinimumTokens));

        Assert.True(block.Tokens >= statements * 7, $"Se esperaba un bloque de {statements * 7} tokens o más: {block.Tokens}.");
        Assert.Equal("a.cs", block.First.Path);
        Assert.Equal("b.cs", block.Second.Path);
    }

    [Fact]
    public void Detector_finds_a_copy_inside_the_same_file()
    {
        var table = NewTokenTable();
        var body = Statements(MinimumTokens / 7 + 5, "\n");
        var second = ProbeClass("Two", body).Replace("namespace Probe;", "", StringComparison.Ordinal);
        var source = Tokenize("a.cs", ProbeClass("One", body) + second, table);

        var block = Assert.Single(FindCopiedBlocks([source], MinimumTokens));

        Assert.Equal(block.First.Path, block.Second.Path);
    }

    [Fact]
    public void Detector_ignores_usings_attributes_namespaces_and_short_repeats()
    {
        var table = NewTokenTable();
        var usings = string.Concat(Enumerable.Range(0, 40).Select(index => $"using System.Name{index};\n"));
        var attributes = string.Concat(Enumerable.Range(0, 20).Select(index => $"[Category(\"c{index}\")]\n"));
        var shared = usings + "namespace Very.Long.Shared.Name.Space;\n" + attributes;
        var shortBody = Statements((MinimumTokens - 40) / 7, "\n");

        SourceTokens[] sources =
        [
            Tokenize("a.cs", shared + "public class One { }", table),
            Tokenize("b.cs", shared + "public class Two { }", table),
            Tokenize("c.cs", ProbeClass("Three", shortBody), table),
            Tokenize("d.cs", ProbeClass("Four", shortBody), table),
        ];

        Assert.Empty(FindCopiedBlocks(sources, MinimumTokens));
    }

    /// <summary>Los <c>.cs</c> escritos a mano de <c>src/</c>, ordenados por ruta: las migraciones las genera EF.</summary>
    private static SourceTokens[] ProductionSources()
    {
        var root = SolutionRoot.FullPath;
        var table = NewTokenTable();
        return Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))
            .Where(path => !path.Split('/').Any(segment => segment is "bin" or "obj" or "Migrations"))
            .Order(StringComparer.Ordinal)
            .Select(path => (Path: path, Text: File.ReadAllText(Path.Combine(root, path))))
            .Where(source => !source.Text.Contains("<auto-generated", StringComparison.Ordinal))
            .Select(source => Tokenize(source.Path, source.Text, table))
            .ToArray();
    }

    private static Dictionary<FilePair, int> ReadBaseline() =>
        File.ReadAllLines(BaselinePath)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('|', StringSplitOptions.TrimEntries))
            .ToDictionary(parts => FilePair.Of(parts[0], parts[1]),
                parts => int.Parse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture));

    private static Dictionary<string, int> NewTokenTable() => new(StringComparer.Ordinal);

    /// <summary>Los tokens de un archivo, cada uno con su número de línea, sin los que se repiten por diseño.</summary>
    private static SourceTokens Tokenize(string path, string text, Dictionary<string, int> table)
    {
        var tree = CSharpSyntaxTree.ParseText(text, ParseOptions, path);
        var lines = tree.GetText().Lines;
        var ids = new List<int>();
        var lineNumbers = new List<int>();

        foreach (var token in tree.GetRoot().DescendantTokens())
        {
            if (token.IsKind(SyntaxKind.EndOfFileToken) || IsRepeatedByDesign(token))
            {
                continue;
            }

            if (!table.TryGetValue(token.Text, out var id))
            {
                id = table.Count;
                table.Add(token.Text, id);
            }

            ids.Add(id);
            lineNumbers.Add(lines.GetLineFromPosition(token.SpanStart).LineNumber + 1);
        }

        return new SourceTokens(path, [.. ids], [.. lineNumbers]);
    }

    /// <summary>Usings, atributos y la declaración del namespace se repiten en todos lados y no son lógica copiada.</summary>
    private static bool IsRepeatedByDesign(SyntaxToken token)
    {
        foreach (var node in token.Parent?.AncestorsAndSelf() ?? [])
        {
            switch (node)
            {
                case UsingDirectiveSyntax or AttributeListSyntax:
                    return true;
                case BaseNamespaceDeclarationSyntax declaration:
                    return token.Parent == declaration || declaration.Name.Span.Contains(token.Span);
            }
        }

        return false;
    }

    /// <summary>
    /// Recorre las ventanas de <paramref name="minimumTokens"/> tokens de cada archivo con un hash rodante. Si una ya
    /// apareció, compara token por token, extiende el bloque todo lo que sigue igual y saltea lo copiado; si no, la anota.
    /// </summary>
    private static List<CopiedBlock> FindCopiedBlocks(SourceTokens[] sources, int minimumTokens)
    {
        var power = Power(minimumTokens);
        var prefixes = sources.Select(source => PrefixHashes(source.Ids)).ToArray();
        var seen = new Dictionary<ulong, List<(int Source, int Start)>>();
        var blocks = new List<CopiedBlock>();

        for (var index = 0; index < sources.Length; index++)
        {
            var start = 0;
            while (start + minimumTokens <= sources[index].Ids.Length)
            {
                var hash = unchecked(prefixes[index][start + minimumTokens] - prefixes[index][start] * power);
                var block = seen.TryGetValue(hash, out var earlier)
                    ? LongestCopy(sources, earlier, index, start, minimumTokens)
                    : null;
                if (block is not null)
                {
                    blocks.Add(block);
                    start += block.Tokens;
                    continue;
                }

                if (earlier is null)
                {
                    earlier = [];
                    seen.Add(hash, earlier);
                }

                earlier.Add((index, start));
                start++;
            }
        }

        return blocks;
    }

    private static CopiedBlock? LongestCopy(SourceTokens[] sources, List<(int Source, int Start)> earlier, int index,
        int start, int minimumTokens)
    {
        var current = sources[index];
        CopiedBlock? longest = null;

        foreach (var (source, candidateStart) in earlier)
        {
            var candidate = sources[source];
            var limit = Math.Min(candidate.Ids.Length - candidateStart, current.Ids.Length - start);
            if (source == index)
            {
                // Dentro del mismo archivo, el bloque copiado no puede pisar el original.
                limit = Math.Min(limit, start - candidateStart);
            }

            var length = 0;
            while (length < limit && candidate.Ids[candidateStart + length] == current.Ids[start + length])
            {
                length++;
            }

            if (length >= minimumTokens && length > (longest?.Tokens ?? 0))
            {
                longest = new CopiedBlock(candidate, candidateStart, current, start, length);
            }
        }

        return longest;
    }

    private static ulong[] PrefixHashes(int[] ids)
    {
        var prefixes = new ulong[ids.Length + 1];
        for (var index = 0; index < ids.Length; index++)
        {
            prefixes[index + 1] = unchecked(prefixes[index] * HashBase + (ulong)ids[index] + 1);
        }

        return prefixes;
    }

    private static ulong Power(int exponent)
    {
        ulong value = 1;
        for (var index = 0; index < exponent; index++)
        {
            value = unchecked(value * HashBase);
        }

        return value;
    }

    private static string ProbeClass(string name, string body) =>
        $"namespace Probe;\npublic class {name}\n{{\n    public int Run(int input)\n    {{\n{body}\n        return input;\n    }}\n}}\n";

    private static string Statements(int count, string separator) =>
        string.Join(separator, Enumerable.Range(0, count).Select(index => $"var value{index} = input + {index};"));

    private sealed record SourceTokens(string Path, int[] Ids, int[] Lines);

    private sealed record CopiedBlock(SourceTokens First, int FirstStart, SourceTokens Second, int SecondStart, int Tokens)
    {
        public string Describe() =>
            $"{Range(First, FirstStart)} = {Range(Second, SecondStart)}";

        private string Range(SourceTokens source, int start) =>
            $"{source.Path}:{source.Lines[start]}-{source.Lines[start + Tokens - 1]}";
    }

    /// <summary>Dos archivos en orden alfabético, o el mismo dos veces si la copia está adentro de uno.</summary>
    private readonly record struct FilePair(string First, string Second)
    {
        public static FilePair Of(string one, string other) =>
            string.CompareOrdinal(one, other) <= 0 ? new FilePair(one, other) : new FilePair(other, one);

        public string BaselineLine(int tokens) => $"{First} | {Second} | {tokens}";

        public override string ToString() => First == Second ? $"{First} (adentro del mismo archivo)" : $"{First} y {Second}";
    }
}
