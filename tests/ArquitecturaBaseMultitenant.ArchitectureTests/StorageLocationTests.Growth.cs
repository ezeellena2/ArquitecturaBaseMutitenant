using ArquitecturaBaseMultitenant.Domain.Common;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ArquitecturaBaseMultitenant.ArchitectureTests;

/// <summary>E10-R: cruza la familia de H01 con las marcas y las claves del modelo, sin conectarse a una base.</summary>
public sealed partial class StorageLocationTests
{
    private const string GrowthFile = "docs/plans/almacenamiento/10-historicos/crecimiento.md";

    [Fact]
    public void Every_table_has_a_growth_family()
    {
        using var context = ArchitectureModel.CreateContext();
        var located = Located(File.ReadLines(InventoryPath)).ToDictionary(row => row.Table, StringComparer.Ordinal);
        var tables = context.Model.GetEntityTypes().GroupBy(TableOf, StringComparer.Ordinal)
            .Select(group => Describe(located[group.Key], group)).ToArray();
        Assert.Contains(tables, entry => entry.Table == "tenant.AuditEntries" && entry.Marked);

        var profiles = File.ReadLines(Path.Combine(SolutionRoot.FullPath, GrowthFile));
        var issues = GrowthIssues(tables, profiles);
        Assert.True(issues.Count == 0, $"{GrowthFile}:{Environment.NewLine}{string.Join(Environment.NewLine, issues)}");
    }

    [Fact]
    public void A_closed_catalog_and_a_marked_history_need_different_profiles()
    {
        var history = new Growth("tenant.Movimientos", "Historial", true, ["TenantId,Id"]);
        var catalog = new Growth("platform.Catalogo", "Catálogo", false, ["Code"]);
        const string bounded = "| Catálogo | Global | acotada | Del seed | Buscar | Code | Mantener | Código retirado | R04 |";
        Assert.Empty(GrowthIssues([history, catalog], [SampleHistory, bounded]));
        Assert.NotEmpty(GrowthIssues([history], []));
        Assert.NotEmpty(GrowthIssues([history with { Family = "" }], [SampleHistory]));
        Assert.NotEmpty(GrowthIssues([history with { Marked = false }], [SampleHistory]));
        Assert.NotEmpty(GrowthIssues([catalog with { Marked = true }], [bounded]));
        Assert.NotEmpty(GrowthIssues([history with { Indexes = ["Id,TenantId"] }], [SampleHistory]));
    }

    [Fact]
    public void Only_a_candidate_can_await_a_marker_and_it_must_be_reclassified_when_marked()
    {
        var candidate = new Growth("tenant.Movimientos", "Historial?", false, ["TenantId,Id"]);
        Assert.Empty(GrowthIssues([candidate], [SampleHistory]));
        Assert.NotEmpty(GrowthIssues([candidate with { Marked = true }], [SampleHistory]));
        Assert.NotEmpty(GrowthIssues([candidate], [SampleHistory, SampleHistory]));
        Assert.NotEmpty(GrowthIssues([candidate], [SampleHistory.Replace("Conservar", "", StringComparison.Ordinal)]));
        Assert.NotEmpty(GrowthIssues([candidate], [SampleHistory.Replace("Conservar", "pendiente", StringComparison.Ordinal)]));
        Assert.NotEmpty(GrowthIssues([candidate], [SampleHistory.Replace("R03", "", StringComparison.Ordinal)]));
    }

    private const string SampleHistory =
        "| Historial | Organización | serie | Conservar | Por fecha | TenantId,Id | Paginar | Demora | R03 |";

    private static Growth Describe(Location row, IGrouping<string, IEntityType> entities)
    {
        var marked = entities.Any(entity => typeof(IGrowsWithoutBound).IsAssignableFrom(entity.ClrType));
        var indexes = entities.SelectMany(entity => entity.GetKeys().Select(key => key.Properties)
                .Concat(entity.GetIndexes().Select(index => index.Properties)))
            .Select(properties => string.Join(",", properties.Select(property => property.Name)))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var names = string.Join(", ", entities.Select(entity => entity.ClrType.Name));
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{row.Table} | {names} | {row.Where} | {row.Family} | IGrowsWithoutBound={marked} | {string.Join(" · ", indexes)}");
        return new Growth(row.Table, row.Family, marked, indexes);
    }

    private static List<string> GrowthIssues(Growth[] tables, IEnumerable<string> lines)
    {
        var issues = new List<string>();
        var families = tables.ToLookup(table => table.Family.TrimEnd('?'), StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            var cells = line.Split('|', StringSplitOptions.TrimEntries);
            if (cells.Length != 11 || cells[1] == "Familia" || cells[1].StartsWith('-')) continue;
            var family = cells[1];
            if (!found.Add(family)) issues.Add($"{family}: familia repetida.");
            if (cells[1..^1].Any(value => value is "" or "—" or "pendiente" or "TBD")
                || cells[3] is not ("estado" or "serie" or "acotada" or "ventana"))
                issues.Add($"{family}: completá el perfil y su tarea de E10-R.");

            var members = families[family];
            if (!members.Any(table => table.Indexes.Contains(cells[6], StringComparer.Ordinal)))
                issues.Add($"{family}: falta una tabla con la clave o índice EF {cells[6]}.");

            foreach (var table in members)
            {
                var candidate = table.Family.EndsWith('?');
                if (candidate && table.Marked || (cells[3] == "serie") != (table.Marked || candidate))
                    issues.Add($"{table.Table}: revisá la marca IGrowsWithoutBound y la familia {table.Family} en H01.");
            }
        }

        issues.AddRange(tables.Where(table => !found.Contains(table.Family.TrimEnd('?')))
            .Select(table => $"{table.Table}: falta clasificar la familia «{table.Family}» de H01."));
        return issues;
    }

    private sealed record Growth(string Table, string Family, bool Marked, string[] Indexes);
}
