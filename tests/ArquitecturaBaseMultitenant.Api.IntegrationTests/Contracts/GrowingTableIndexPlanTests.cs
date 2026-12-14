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

    // KAN-852: el mismo EXISTS correlacionado sale fila por fila (la igualdad con la fila de afuera queda en el filtro) o con una
    // tabla hash (la columna pasa a ser la salida de la subconsulta), según las estadísticas. Las dos dan el mismo veredicto.
    [Theory]
    [InlineData("EntityId", false)]
    [InlineData("ActorId", true)]
    public void A_correlated_exists_gets_the_same_verdict_hashed_or_row_by_row(string key, bool fullRead)
    {
        const string tenant = "(a.\\\"TenantId\\\" = '00000000-0000-0000-0000-000000000001'::uuid)";
        var rowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "(((a.\"ActorKind\")::text = 'User'::text) AND (a.\"{{key}}\" = r.\"Id\"))"}]}
            """);
        var hashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY (r.\"Id\" = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2", "Output": ["a.\"{{key}}\""],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "a.\"{{key}}\""], "Index Cond": "{{tenant}}",
                 "Filter": "((a.\"ActorKind\")::text = 'User'::text)"}]}]}
            """);

        string[] expected = fullRead ? [Audit] : [];
        Assert.Equal(expected, GrowingTableIndexPlan.FullReads(rowByRow, Growing, Indexed));
        Assert.Equal(expected, GrowingTableIndexPlan.FullReads(hashed, Growing, Indexed));
    }

    [Fact]
    public void Comparing_with_a_hash_table_is_not_an_index_lookup()
    {
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan("""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "(a.\"TenantId\" = '00000000-0000-0000-0000-000000000001'::uuid)",
             "Filter": "(((a.\"ActorKind\")::text = 'User'::text) OR (ANY (a.\"EntityId\" = (hashed SubPlan 3).col1)))"}
            """), Growing, Indexed));
    }

    // Un único «cuando hay valor» (TenantId, ExecutionId, UserId) WHERE UserId IS NOT NULL no sirve a buscar por ExecutionId sola.
    [Fact]
    public async Task A_partial_index_that_needs_a_later_key_column_does_not_serve_the_earlier_one()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), ct);
        await using (var create = new NpgsqlCommand("""
            CREATE TEMP TABLE "Kan852Recipients" ("TenantId" uuid, "ExecutionId" uuid, "UserId" uuid, "OutboxMessageId" uuid);
            CREATE UNIQUE INDEX ON "Kan852Recipients" ("TenantId", "ExecutionId", "UserId") WHERE "UserId" IS NOT NULL;
            CREATE INDEX ON "Kan852Recipients" ("TenantId", "OutboxMessageId") WHERE "OutboxMessageId" IS NOT NULL;
            """, connection)) await create.ExecuteNonQueryAsync(ct);

        var indexed = await RequestSqlRecorder.IndexedColumnsAsync(connection, null, ct);

        var columns = Assert.Single(indexed, entry => entry.Key.EndsWith(".\"Kan852Recipients\"", StringComparison.Ordinal)).Value;
        Assert.Equal(["OutboxMessageId"], columns);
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
