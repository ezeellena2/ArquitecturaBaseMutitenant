using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>El detector de KAN-726: qué consultas de una página cuentan o saltan filas de una tabla que crece sin fin.</summary>
public sealed class GrowingTablePagingTests
{
    private const string Audit = "tenant.\"AuditEntries\"";
    private static readonly HashSet<string> Growing = new(StringComparer.Ordinal) { Audit };

    /// <summary>
    /// Las rutas que el 2026-12-13 contaban o saltaban filas de una tabla que crece sin fin (KAN-844). La línea base solo puede
    /// sacar entradas de acá: una ruta o una tabla que no esté en esta lista no entra.
    /// </summary>
    private static readonly Dictionary<string, string> Frozen = new(StringComparer.Ordinal)
    {
        ["GET /api/organization/audit/actors/paged"] = Audit,
        ["GET /api/organization/forms/catalogs/sample-contacts"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/forms/catalogs/sources/contacts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/integrations/{id}/feedback"] = "tenant.\"IntegrationFeedback\"",
        ["GET /api/organization/whatsapp/broadcasts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/whatsapp/contacts/tags"] = "tenant.\"WhatsAppCustomers\"",
        ["GET /api/organization/whatsapp/contacts/{id}/conversations"] = "tenant.\"WhatsAppChats\"",
        ["POST /api/organization/forms/documents/search"] = "tenant.\"FormDocuments\"",
        ["POST /api/organization/forms/{id}/own-records/facet-options"] = "tenant.\"FormRecordValues\"",
        ["POST /api/organization/forms/{id}/own-records/search"] = "tenant.\"FormRecords\"",
        ["POST /api/organization/forms/{id}/records/facet-options"] = "tenant.\"FormRecords\"",
        ["POST /api/organization/forms/{id}/records/search"] = "tenant.\"FormRecords\"",
    };

    [Theory]
    [InlineData("SELECT count(*)::int\nFROM tenant.\"AuditEntries\" AS a\nWHERE a.\"TenantId\" = @t")]
    [InlineData("SELECT s.\"Id\"\nFROM (\n    SELECT a.\"Id\"\n    FROM tenant.\"AuditEntries\" AS a\n    ORDER BY a.\"Id\"\n    LIMIT @p OFFSET @p0\n) AS s")]
    [InlineData("SELECT count(*)::int\nFROM tenant.\"AuditEntries\" AS a\nLIMIT @p")]
    public void A_total_count_or_an_offset_over_a_growing_table_is_an_offense(string sql)
    {
        Assert.Equal([Audit], GrowingTablePaging.Offenses([sql], Growing));
        Assert.ThrowsAny<Exception>(() => GrowingTablePaging.Assert("GET /api/test/audit", [sql], Growing));
    }

    [Theory]
    [InlineData("SELECT a.\"Id\"\nFROM tenant.\"AuditEntries\" AS a\nWHERE a.\"OccurredAtUtc\" < @after\nORDER BY a.\"OccurredAtUtc\" DESC\nLIMIT @p")]
    [InlineData("SELECT count(*)::int\nFROM tenant.\"Roles\" AS r\nWHERE EXISTS (SELECT 1 FROM tenant.\"AuditEntries\" AS a)")]
    [InlineData("SELECT r.\"Id\"\nFROM tenant.\"Roles\" AS r\nLIMIT @p OFFSET @p0")]
    // Un conteo correlacionado en la lista del SELECT no es el de la página: la tabla principal es la de los formularios.
    [InlineData("SELECT f.\"Id\", (\n    SELECT count(*)::int\n    FROM tenant.\"AuditEntries\" AS a\n    WHERE a.\"FormId\" = f.\"Id\")\nFROM tenant.\"Roles\" AS f\nLIMIT @p OFFSET @p0")]
    // El conteo con tope que recomienda la regla: query.Take(1001).CountAsync().
    [InlineData("SELECT count(*)::int\nFROM (\n    SELECT 1\n    FROM tenant.\"AuditEntries\" AS a\n    WHERE a.\"TenantId\" = @t\n    LIMIT @p\n) AS t")]
    public void A_cursor_page_a_capped_count_or_a_count_over_a_bounded_table_passes(string sql)
    {
        Assert.Empty(GrowingTablePaging.Offenses([sql], Growing));
        GrowingTablePaging.Assert("GET /api/test/roles", [sql], Growing);
    }

    [Fact]
    public void The_baseline_only_takes_out_frozen_entries_and_its_ceiling_follows_it()
    {
        var extra = GrowingTablePaging.Baseline
            .Where(entry => !Frozen.TryGetValue(entry.Key, out var table) || table != entry.Value)
            .Select(entry => $"{entry.Key} → {entry.Value}")
            .ToArray();
        Assert.True(extra.Length == 0, $"La línea base de GrowingTablePaging no se agranda: {string.Join("; ", extra)}.");
        var count = GrowingTablePaging.Baseline.Count;
        Assert.True(count == GrowingTablePaging.BaselineCeiling,
            $"La línea base tiene {count} rutas y su techo es {GrowingTablePaging.BaselineCeiling}: dejá BaselineCeiling en {count}.");
    }
}
