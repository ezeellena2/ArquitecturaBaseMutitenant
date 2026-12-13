using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>El detector de KAN-726: qué consultas de una página cuentan o saltan filas de una tabla que crece sin fin.</summary>
public sealed class GrowingTablePagingTests
{
    private static readonly HashSet<string> Growing = new(StringComparer.Ordinal) { "tenant.\"AuditEntries\"" };

    [Fact]
    public void A_total_count_or_an_offset_over_a_growing_table_is_an_offense_even_inside_a_subquery()
    {
        string[] commands =
        [
            "SELECT count(*)::int\nFROM tenant.\"AuditEntries\" AS a\nWHERE a.\"TenantId\" = @t",
            "SELECT s.\"Id\"\nFROM (\n    SELECT a.\"Id\"\n    FROM tenant.\"AuditEntries\" AS a\n    ORDER BY a.\"Id\"\n    LIMIT @p OFFSET @p0\n) AS s",
        ];

        Assert.Equal(["tenant.\"AuditEntries\""], GrowingTablePaging.Offenses(commands, Growing));
        Assert.ThrowsAny<Exception>(() => GrowingTablePaging.Assert("GET /api/test/audit", commands, Growing));
    }

    [Fact]
    public void A_cursor_page_or_a_count_over_a_bounded_table_passes()
    {
        string[] commands =
        [
            "SELECT a.\"Id\"\nFROM tenant.\"AuditEntries\" AS a\nWHERE a.\"OccurredAtUtc\" < @after\nORDER BY a.\"OccurredAtUtc\" DESC\nLIMIT @p",
            "SELECT count(*)::int\nFROM tenant.\"Roles\" AS r\nWHERE EXISTS (SELECT 1 FROM tenant.\"AuditEntries\" AS a)",
            "SELECT r.\"Id\"\nFROM tenant.\"Roles\" AS r\nLIMIT @p OFFSET @p0",
            // Un conteo correlacionado en la lista del SELECT no es el de la página: la tabla principal es la de los formularios.
            "SELECT f.\"Id\", (\n    SELECT count(*)::int\n    FROM tenant.\"AuditEntries\" AS a\n    WHERE a.\"FormId\" = f.\"Id\")\nFROM tenant.\"Roles\" AS f\nLIMIT @p OFFSET @p0",
        ];

        Assert.Empty(GrowingTablePaging.Offenses(commands, Growing));
        GrowingTablePaging.Assert("GET /api/test/roles", commands, Growing);
    }

    [Fact]
    public void The_baseline_only_shrinks_and_every_entry_names_a_table()
    {
        var count = GrowingTablePaging.Baseline.Count;
        Assert.True(count == GrowingTablePaging.BaselineCeiling, count > GrowingTablePaging.BaselineCeiling
            ? $"La línea base tiene {count} rutas y el techo es {GrowingTablePaging.BaselineCeiling}: solo baja."
            : $"La línea base bajó a {count}: dejá BaselineCeiling en {count}.");
        Assert.All(GrowingTablePaging.Baseline.Values, table => Assert.Matches(@"^\w+\.""[^""]+""$", table));
    }
}
