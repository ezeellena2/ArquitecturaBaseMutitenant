using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Contracts;

/// <summary>El detector de KAN-724: qué planes leen entera una tabla que crece sin fin.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class GrowingTableIndexPlanTests(ApiFactory factory)
{
    private const string Audit = "tenant.\"AuditEntries\"";
    private static readonly HashSet<string> Growing = new(StringComparer.Ordinal) { Audit };
    private static readonly Dictionary<string, HashSet<string>> Indexed = new(StringComparer.Ordinal)
    {
        [Audit] = new(StringComparer.Ordinal) { "Id", "EntityId", "OccurredAtUtc" },
    };

    [Fact]
    public async Task A_listing_filtered_by_a_column_without_an_index_fails_naming_the_table_and_the_query()
    {
        var ct = TestContext.Current.CancellationToken;
        const string sql = "SELECT a.\"Id\" FROM tenant.\"AuditEntries\" AS a WHERE a.\"ActorKind\" = 'User' LIMIT 100";
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), ct);
        await using (var off = new NpgsqlCommand("SET enable_seqscan = off", connection)) await off.ExecuteNonQueryAsync(ct);
        await using var explain = new NpgsqlCommand("EXPLAIN (FORMAT JSON, VERBOSE) " + sql, connection);
        var plan = (string)(await explain.ExecuteScalarAsync(ct))!;
        var indexed = await RequestSqlRecorder.IndexedColumnsAsync(connection, null, ct);

        Assert.True(GrowingTableIndexPlan.FullReads(plan, Growing, indexed).SequenceEqual([Audit]), plan);
        var failure = Assert.ThrowsAny<Exception>(() =>
            GrowingTableIndexPlan.Assert("GET /api/test/audit", [new RequestSqlRecorder.Command(sql, [], plan)], Growing, indexed));
        Assert.Contains(Audit, failure.Message, StringComparison.Ordinal);
        Assert.Contains(sql, failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_table_read_whole_or_a_whole_index_is_a_full_read_and_a_bounded_table_is_ignored()
    {
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(
            Plan("""{"Node Type": "Seq Scan", "Relation Name": "AuditEntries", "Schema": "tenant"}"""), Growing, Indexed));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(
            Plan("""{"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Index Name": "PK_AuditEntries"}"""),
            Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(
            Plan("""{"Node Type": "Seq Scan", "Relation Name": "Roles", "Schema": "tenant"}"""), Growing, Indexed));
    }

    [Fact]
    public void An_organization_scan_passes_when_its_filter_has_an_index_or_no_equality()
    {
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan("""
            {"Node Type": "Limit", "Plans": [
              {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant",
               "Index Cond": "(a.\"TenantId\" = (NULLIF(current_setting('app.tenant_id'::text, true), ''::text))::uuid)",
               "Filter": "(a.\"EntityId\" = '00000000-0000-0000-0000-000000000001'::uuid)"},
              {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant",
               "Index Cond": "(a.\"TenantId\" = '00000000-0000-0000-0000-000000000001'::uuid)",
               "Filter": "(NOT a.\"IsHidden\")"},
              {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant",
               "Recheck Cond": "((a.\"TenantId\" = '00000000-0000-0000-0000-000000000001'::uuid) AND (a.\"EntityId\" = a0.\"Id\"))"}]}
            """), Growing, Indexed));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan("""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant",
             "Index Cond": "(a.\"TenantId\" = '00000000-0000-0000-0000-000000000001'::uuid)",
             "Filter": "((a.\"ActorKind\")::text = 'User'::text)"}
            """), Growing, Indexed));
    }

    /// <summary>Las lecturas enteras del 2026-12-13. La línea base solo puede sacar entradas de acá.</summary>
    private static readonly Dictionary<string, string[]> Frozen = new(StringComparer.Ordinal)
    {
        ["GET /api/me/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        ["GET /api/organization/assistant/conversations"] = ["tenant.\"AssistantConversations\""],
        ["GET /api/organization/forms/pending"] = ["tenant.\"FormRecords\""],
        ["GET /api/platform/assistant/conversations"] = ["platform.\"PlatformAssistantConversations\"", "platform.\"PlatformAssistantMessages\""],
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/people"] = ["platform.\"PlatformWhatsAppChats\""],
    };

    [Fact]
    public void The_baseline_only_takes_out_frozen_entries_and_its_ceiling_follows_it()
    {
        var extra = GrowingTableIndexPlan.Baseline
            .SelectMany(entry => entry.Value.Select(table => (Route: entry.Key, Table: table)))
            .Where(entry => !Frozen.TryGetValue(entry.Route, out var tables) || !tables.Contains(entry.Table, StringComparer.Ordinal))
            .Select(entry => $"{entry.Route} → {entry.Table}")
            .ToArray();
        Assert.True(extra.Length == 0, $"La línea base de GrowingTableIndexPlan no se agranda: {string.Join("; ", extra)}.");
        Assert.True(GrowingTableIndexPlan.Baseline.Count == GrowingTableIndexPlan.BaselineCeiling,
            $"La línea base tiene {GrowingTableIndexPlan.Baseline.Count} rutas y su techo es {GrowingTableIndexPlan.BaselineCeiling}.");
    }

    [Fact]
    public void A_page_without_any_plan_fails()
    {
        Assert.ThrowsAny<Exception>(() => GrowingTableIndexPlan.Assert("GET /api/test/audit",
            [new RequestSqlRecorder.Command("SELECT 1", [])], Growing, Indexed));
    }

    private static string Plan(string root) => $$"""[{"Plan": {{root}}}]""";
}
