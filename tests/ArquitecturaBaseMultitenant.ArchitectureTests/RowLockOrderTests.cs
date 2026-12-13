using System.Text.RegularExpressions;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>
/// KAN-677: dos transacciones que bloquean las mismas filas en distinto orden se traban, y PostgreSQL corta una. Todo
/// <c>FOR UPDATE</c> o <c>FOR SHARE</c> del SQL de <c>src/</c> que puede tomar varias filas ordena por clave
/// (<c>ORDER BY</c>) o toma una sola (<c>LIMIT 1</c>). Los que bloquean una fila por su clave única están en
/// <c>RowLockSingleRowList.txt</c>, con la cantidad de cada archivo: uno nuevo se agrega a mano.
/// </summary>
public sealed partial class RowLockOrderTests
{
    private const string ListName = "RowLockSingleRowList.txt";

    private static readonly string ListPath = Path.Combine(SolutionRoot.FullPath, "tests",
        "ArquitecturaBaseMultitenant.ArchitectureTests", ListName);

    [Fact]
    public void Every_lock_of_several_rows_takes_them_in_key_order()
    {
        var found = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var file in SourceFiles())
        {
            var count = UnorderedLocks(File.ReadAllText(file));
            if (count > 0) found[Path.GetRelativePath(SolutionRoot.FullPath, file).Replace('\\', '/')] = count;
        }

        var failures = Compare(found, ReadList());

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Theory]
    [InlineData("""SELECT * FROM tenant."Rows" WHERE "TenantId" = {tenantId} ORDER BY "Id" FOR UPDATE""", 0)]
    [InlineData("""SELECT * FROM tenant."Rows" WHERE "TenantId" = {tenantId} LIMIT 1 FOR UPDATE SKIP LOCKED""", 0)]
    [InlineData("""SELECT * FROM tenant."Rows" WHERE "TenantId" = {tenantId} FOR UPDATE""", 1)]
    [InlineData("""SELECT * FROM tenant."Rows" WHERE "Id" = ANY({ids}) FOR NO KEY UPDATE""", 1)]
    [InlineData("""SELECT 1 FROM identity."Users" u WHERE u."Id" = ANY({ids}) FOR SHARE OF u""", 1)]
    [InlineData("""// FOR UPDATE toma el bloqueo de cada fila""", 0)]
    [InlineData("""CREATE POLICY p ON tenant."Rows" FOR UPDATE USING (true)""", 0)]
    public void Detector_counts_only_unordered_row_locks(string sql, int expected) =>
        Assert.Equal(expected, UnorderedLocks(sql));

    [Fact]
    public void A_listed_file_passes_only_with_its_exact_count()
    {
        var list = new Dictionary<string, int>(StringComparer.Ordinal) { ["a.cs"] = 1 };

        Assert.Empty(Compare(new(StringComparer.Ordinal) { ["a.cs"] = 1 }, list));
        Assert.Single(Compare(new(StringComparer.Ordinal) { ["a.cs"] = 2 }, list));
        Assert.Single(Compare(new(StringComparer.Ordinal) { ["a.cs"] = 1, ["b.cs"] = 1 }, list));
        Assert.Single(Compare(new(StringComparer.Ordinal), list));
    }

    /// <summary>Los bloqueos sin <c>ORDER BY</c> ni <c>LIMIT 1</c> entre su <c>SELECT</c> y el <c>FOR</c>.</summary>
    private static int UnorderedLocks(string text)
    {
        var count = 0;
        foreach (Match match in LockClause().Matches(text))
        {
            var lineStart = text.LastIndexOf('\n', match.Index) + 1;
            var line = text[lineStart..match.Index].TrimStart();
            if (line.StartsWith("//", StringComparison.Ordinal) || line.StartsWith('*')) continue;
            if (text[Math.Max(0, match.Index - 300)..match.Index].Contains("POLICY", StringComparison.Ordinal)) continue;

            var select = text.LastIndexOf("SELECT", match.Index, StringComparison.Ordinal);
            var statement = select < 0 ? string.Empty : text[select..match.Index];
            if (statement.Contains("ORDER BY", StringComparison.Ordinal) || LimitOne().IsMatch(statement)) continue;
            count++;
        }

        return count;
    }

    private static List<string> Compare(Dictionary<string, int> found, Dictionary<string, int> list)
    {
        var failures = new List<string>();
        foreach (var (file, count) in found.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            if (!list.TryGetValue(file, out var listed))
                failures.Add($"{file}: {count} bloqueo(s) de varias filas sin ORDER BY. Ordená por clave, o si toma una sola fila por su clave única, sumalo a {ListName}: «{file} | {count}».");
            else if (listed != count)
                failures.Add($"{file}: {ListName} dice {listed} y hay {count}. Ordená el nuevo por clave o corregí la línea: «{file} | {count}».");
        }

        failures.AddRange(list.Keys.Where(file => !found.ContainsKey(file)).Order(StringComparer.Ordinal)
            .Select(file => $"{file}: ya no tiene bloqueos sin orden; borrá su línea de {ListName}."));
        return failures;
    }

    private static Dictionary<string, int> ReadList() =>
        File.ReadLines(ListPath)
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split(" | "))
            .ToDictionary(parts => parts[0], parts => int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture),
                StringComparer.Ordinal);

    private static IEnumerable<string> SourceFiles()
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(Path.Combine(SolutionRoot.FullPath, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}bin{separator}", StringComparison.Ordinal)
                && !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                && !file.EndsWith(".Designer.cs", StringComparison.Ordinal)
                && !file.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal));
    }

    [GeneratedRegex(@"\bFOR\s+(?:NO\s+KEY\s+)?(?:UPDATE|SHARE)\b")]
    private static partial Regex LockClause();

    [GeneratedRegex(@"LIMIT\s+1\b")]
    private static partial Regex LimitOne();
}
