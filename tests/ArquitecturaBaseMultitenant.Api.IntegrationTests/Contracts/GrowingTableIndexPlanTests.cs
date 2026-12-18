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

    [Fact]
    public void A_filter_wrapped_in_lower_and_cast_is_not_covered_by_the_organization_key()
    {
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan("""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant",
             "Index Cond": "(a.\"TenantId\" = '00000000-0000-0000-0000-000000000001'::uuid)",
             "Filter": "(lower((a.\"ActorKind\")::text) = 'user'::text)"}
            """), Growing, Indexed));
    }

    [Fact]
    public void A_function_over_an_indexed_column_is_not_served_by_a_simple_column_index_hashed_or_row_by_row()
    {
        const string tenant = "(a.\\\"TenantId\\\" = '00000000-0000-0000-0000-000000000001'::uuid)";
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "{{tenant}}",
             "Filter": "(lower((a.\"EntityId\")::text) = '00000000-0000-0000-0000-000000000001'::text)"}
            """), Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "{{tenant}}",
             "Filter": "((lower((a.\"ActorKind\")::text) = 'user'::text) AND (a.\"EntityId\" = '00000000-0000-0000-0000-000000000001'::uuid))"}
            """), Growing, Indexed));

        var rowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "(((a.\"ActorKind\")::text = 'User'::text) AND (lower((a.\"EntityId\")::text) = lower((r.\"Id\")::text)))"}]}
            """);
        var hashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY (lower((r.\"Id\")::text) = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2",
               "Output": ["lower((a.\"EntityId\")::text)"],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "a.\"EntityId\""], "Index Cond": "{{tenant}}",
                 "Filter": "((a.\"ActorKind\")::text = 'User'::text)"}]}]}
            """);
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(rowByRow, Growing, Indexed));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(hashed, Growing, Indexed));
    }

    private const string ActorFilter = """((a."ActorKind")::text = 'User'::text)""";
    private const string EntityFilter = """(a."EntityId" = '03b264c5-9540-3666-634a-c75d828439bc'::uuid)""";

    [Fact]
    public void Is_true_preserves_an_unindexed_equality()
    {
        AssertFilterCoverage(ActorFilter + " IS TRUE", fullRead: true);
    }

    [Fact]
    public void Coalesce_with_false_preserves_an_unindexed_equality()
    {
        AssertFilterCoverage("COALESCE(" + ActorFilter + ", false)", fullRead: true);
        AssertFilterCoverage("""COALESCE(((a."ActorKind")::text = 'U'', OR (x = y)'::text), false)""", fullRead: true);
    }

    [Fact]
    public void Boolean_wrappers_preserve_every_branch_of_an_or_filter()
    {
        AssertFilterCoverage("(" + ActorFilter + " OR " + EntityFilter + ") IS TRUE", fullRead: true);
        AssertFilterCoverage("COALESCE((" + ActorFilter + " OR " + EntityFilter + "), false) IS TRUE", fullRead: true);
    }

    [Fact]
    public void A_wrapped_indexed_equality_bounds_an_and_only_when_required()
    {
        AssertFilterCoverage(ActorFilter + " AND (" + EntityFilter + " IS TRUE)", fullRead: false);
        AssertFilterCoverage(ActorFilter + " AND COALESCE(" + EntityFilter + ", false)", fullRead: false);
        AssertFilterCoverage(ActorFilter + " AND COALESCE(" + EntityFilter + ", true)", fullRead: true);
        AssertFilterCoverage(ActorFilter + " AND COALESCE(" + EntityFilter + ", " + ActorFilter + ", false)", fullRead: true);
    }

    [Fact]
    public void Boolean_wrappers_do_not_turn_literals_or_null_checks_into_equalities()
    {
        AssertFilterCoverage("""COALESCE((a."ActorKind" <> 'a = b OR (x = y)'::text), false)""", fullRead: false);
        AssertFilterCoverage("""(a."ActorKind" IS NOT NULL) IS TRUE""", fullRead: false);
    }

    private static void AssertFilterCoverage(string filter, bool fullRead)
    {
        var plan = Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "(a.\"TenantId\" = 'c4ca4238-a0b9-2382-0dcc-509a6f75849b'::uuid)",
             "Filter": {{System.Text.Json.JsonSerializer.Serialize(filter)}} }
            """);
        string[] expected = fullRead ? [Audit] : [];
        Assert.Equal(expected, GrowingTableIndexPlan.FullReads(plan, Growing, Indexed));
    }

    [Fact]
    public void An_or_filter_requires_every_branch_to_be_indexed_while_an_outer_and_bounds_the_scan()
    {
        const string tenant = "(a.\\\"TenantId\\\" = 'c4ca4238-a0b9-2382-0dcc-509a6f75849b'::uuid)";
        const string entityId = "'03b264c5-9540-3666-634a-c75d828439bc'::uuid";

        // Plan 4: lower(ActorKind) = 'user' OR EntityId = <uuid> sobre Bitmap Heap Scan limitado solo por TenantId.
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "((lower((a.\"ActorKind\")::text) = 'user'::text) OR (a.\"EntityId\" = {{entityId}}))"}
            """), Growing, Indexed));

        // Plan 10: ActorKind = 'User' OR EntityId = <uuid> sin lower, también recorre toda la organización.
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "(((a.\"ActorKind\")::text = 'User'::text) OR (a.\"EntityId\" = {{entityId}}))"}
            """), Growing, Indexed));

        // Control AND del plan 3 (tanto en Index Cond como en Filter) y una igualdad indexable común por fuera de un grupo OR.
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "({{tenant}} AND (a.\"EntityId\" = {{entityId}}))",
             "Filter": "(lower((a.\"ActorKind\")::text) = 'user'::text)"}
            """), Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "((((a.\"ActorKind\")::text = 'User'::text) OR ((a.\"Action\")::text = 'Created'::text)) AND (a.\"EntityId\" = {{entityId}}))"}
            """), Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "((a.\"EntityId\" = {{entityId}}) OR (a.\"Id\" = {{entityId}}))"}
            """), Growing, Indexed));

        // Literales con palabras OR/AND, paréntesis y comillas escapadas no deben confundirse con operadores booleanos.
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "((a.\"EntityType\")::text = 'Role OR (a.\"EntityId\" = ''03b264c5-9540-3666-634a-c75d828439bc'') AND x'::text)"}
            """), Growing, Indexed));

        // Equivalencia entre EXISTS correlacionado y hashed SubPlan cuando el filtro interno tiene un OR no acotado.
        var unmanagedOrRowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "((((a.\"ActorKind\")::text = 'User'::text) OR (a.\"EntityId\" = {{entityId}})) AND (a.\"ActorId\" = r.\"Id\"))"}]}
            """);
        var unmanagedOrHashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY (r.\"Id\" = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2", "Output": ["a.\"ActorId\""],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "a.\"ActorId\""], "Index Cond": "{{tenant}}",
                 "Filter": "(((a.\"ActorKind\")::text = 'User'::text) OR (a.\"EntityId\" = {{entityId}}))"}]}]}
            """);
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(unmanagedOrRowByRow, Growing, Indexed));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(unmanagedOrHashed, Growing, Indexed));

        var boundedOrRowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "((((a.\"ActorKind\")::text = 'User'::text) OR ((a.\"Action\")::text = 'Created'::text)) AND (a.\"EntityId\" = r.\"Id\"))"}]}
            """);
        var boundedOrHashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY (r.\"Id\" = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2", "Output": ["a.\"EntityId\""],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "a.\"EntityId\""], "Index Cond": "{{tenant}}",
                 "Filter": "(((a.\"ActorKind\")::text = 'User'::text) OR ((a.\"Action\")::text = 'Created'::text))"}]}]}
            """);
        Assert.Empty(GrowingTableIndexPlan.FullReads(boundedOrRowByRow, Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(boundedOrHashed, Growing, Indexed));
    }

    [Fact]
    public void Casting_uuid_to_text_breaks_index_coverage_while_compatible_varchar_to_text_casts_keep_it()
    {
        const string tenant = "(a.\\\"TenantId\\\" = 'c4ca4238-a0b9-2382-0dcc-509a6f75849b'::uuid)";

        // Plan 5 vs Plan 2: EntityId es uuid; EntityId::text cambia la expresión indexada, mientras que la búsqueda uuid la conserva.
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Bitmap Heap Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Recheck Cond": "{{tenant}}",
             "Filter": "((a.\"EntityId\")::text = '03b264c5-9540-3666-634a-c75d828439bc'::text)"}
            """), Growing, Indexed));
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "{{tenant}}",
             "Filter": "((a.\"EntityId\")::uuid = '03b264c5-9540-3666-634a-c75d828439bc'::uuid)"}
            """), Growing, Indexed));

        // Conversión compatible varchar -> text (como usa PostgreSQL en comparaciones legítimas) frente a truncamiento varchar(4).
        var indexedWithEntityType = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
        {
            [Audit] = new(StringComparer.Ordinal) { "Id", "EntityId", "EntityType" },
        };
        Assert.Empty(GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "{{tenant}}",
             "Filter": "((a.\"EntityType\")::text = 'Invitation'::text)"}
            """), Growing, indexedWithEntityType));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a",
             "Index Cond": "{{tenant}}",
             "Filter": "((a.\"EntityType\")::character varying(4) = 'Invi'::text)"}
            """), Growing, indexedWithEntityType));

        // Clasificación equivalente de claves de subconsultas hash y correlacionadas con uuid::text y con varchar::text.
        var uuidCastRowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "(((a.\"ActorKind\")::text = 'User'::text) AND ((a.\"EntityId\")::text = (r.\"Name\")::text))"}]}
            """);
        var uuidCastHashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY ((r.\"Name\")::text = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2",
               "Output": ["(a.\"EntityId\")::text"],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "(a.\"EntityId\")::text"], "Index Cond": "{{tenant}}",
                 "Filter": "((a.\"ActorKind\")::text = 'User'::text)"}]}]}
            """);
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(uuidCastRowByRow, Growing, indexedWithEntityType));
        Assert.Equal([Audit], GrowingTableIndexPlan.FullReads(uuidCastHashed, Growing, indexedWithEntityType));

        var varcharCastRowByRow = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(EXISTS(SubPlan 1))", "Plans": [
              {"Node Type": "Index Scan", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 1",
               "Relation Name": "AuditEntries", "Schema": "tenant", "Alias": "a", "Index Cond": "{{tenant}}",
               "Filter": "(((a.\"ActorKind\")::text = 'User'::text) AND ((a.\"EntityType\")::text = (r.\"Name\")::text))"}]}
            """);
        var varcharCastHashed = Plan($$"""
            {"Node Type": "Index Scan", "Relation Name": "Roles", "Schema": "tenant", "Alias": "r",
             "Filter": "(ANY ((r.\"Name\")::text = (hashed SubPlan 2).col1))", "Plans": [
              {"Node Type": "Result", "Parent Relationship": "SubPlan", "Subplan Name": "SubPlan 2",
               "Output": ["(a.\"EntityType\")::text"],
               "Plans": [
                {"Node Type": "Index Scan", "Parent Relationship": "Outer", "Relation Name": "AuditEntries", "Schema": "tenant",
                 "Alias": "a", "Output": ["a.\"Id\"", "(a.\"EntityType\")::text"], "Index Cond": "{{tenant}}",
                 "Filter": "((a.\"ActorKind\")::text = 'User'::text)"}]}]}
            """);
        Assert.Empty(GrowingTableIndexPlan.FullReads(varcharCastRowByRow, Growing, indexedWithEntityType));
        Assert.Empty(GrowingTableIndexPlan.FullReads(varcharCastHashed, Growing, indexedWithEntityType));
    }

    [Fact]
    public async Task A_partial_index_filtered_by_an_unrelated_column_does_not_cover_the_time_key()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), ct);
        await using (var create = new NpgsqlCommand("""
            CREATE TEMP TABLE "Probe852" ("TenantId" uuid, "CreatedAtUtc" timestamptz, "Text" text);
            CREATE INDEX ON "Probe852" ("TenantId", "CreatedAtUtc") WHERE "Text" IS NOT NULL;
            """, connection)) await create.ExecuteNonQueryAsync(ct);
        var indexed = await RequestSqlRecorder.IndexedColumnsAsync(connection, null, ct);
        Assert.DoesNotContain(indexed, entry => entry.Key.EndsWith(".\"Probe852\"", StringComparison.Ordinal)
            && entry.Value.Contains("CreatedAtUtc"));
    }

    [Fact]
    public async Task Partial_indexes_require_predicates_implied_by_lookup_and_preserve_self_not_null_columns()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), ct);
        await using (var create = new NpgsqlCommand("""
            CREATE TEMP TABLE "Probe852Predicates" (
                "TenantId" uuid,
                "NullOnlyKey" uuid,
                "CompoundAndKey" uuid,
                "CompoundOrKey" timestamptz,
                "Text" text,
                "AuthorName" text,
                "Wamid" text,
                "RespondentUserId" uuid,
                "OutboxMessageId" uuid
            );
            CREATE INDEX ON "Probe852Predicates" ("TenantId", "NullOnlyKey") WHERE "NullOnlyKey" IS NULL;
            CREATE INDEX ON "Probe852Predicates" ("TenantId", "CompoundAndKey") WHERE "CompoundAndKey" IS NOT NULL AND "Text" IS NOT NULL;
            CREATE INDEX ON "Probe852Predicates" ("TenantId", "CompoundOrKey") WHERE "Text" IS NOT NULL OR "AuthorName" IS NOT NULL;
            CREATE UNIQUE INDEX ON "Probe852Predicates" ("TenantId", "Wamid") WHERE "Wamid" IS NOT NULL;
            CREATE INDEX ON "Probe852Predicates" ("TenantId", "RespondentUserId") WHERE "RespondentUserId" IS NOT NULL;
            CREATE INDEX ON "Probe852Predicates" ("TenantId", "OutboxMessageId") WHERE "OutboxMessageId" IS NOT NULL;
            """, connection)) await create.ExecuteNonQueryAsync(ct);

        var indexed = await RequestSqlRecorder.IndexedColumnsAsync(connection, null, ct);

        var probeColumns = Assert.Single(indexed, entry => entry.Key.EndsWith(".\"Probe852Predicates\"", StringComparison.Ordinal)).Value;
        Assert.Equal(["OutboxMessageId", "RespondentUserId", "Wamid"], [.. probeColumns.Order(StringComparer.Ordinal)]);
        Assert.Contains("Wamid", indexed["tenant.\"WhatsAppChatMessages\""]);
        Assert.DoesNotContain("CreatedAtUtc", indexed["tenant.\"WhatsAppChatMessages\""]);
        Assert.Contains("RespondentUserId", indexed["tenant.\"FormRecords\""]);
        Assert.Contains("OutboxMessageId", indexed["tenant.\"FormActionRecipients\""]);
        Assert.Contains("OutboxMessageId", indexed["identity.\"WhatsAppMessages\""]);
    }

    [Fact]
    public async Task An_invalid_index_is_excluded_from_indexed_columns()
    {
        var ct = TestContext.Current.CancellationToken;
        var schema = $"kan852_{Guid.NewGuid():N}";
        await using var admin = new NpgsqlConnection(factory.AdminConnectionString);
        await admin.OpenAsync(ct);
        try
        {
            await using (var setup = new NpgsqlCommand($"""
                CREATE SCHEMA "{schema}";
                CREATE TABLE "{schema}"."BrokenLookup" ("TenantId" uuid NOT NULL, "Code" text NOT NULL);
                INSERT INTO "{schema}"."BrokenLookup" VALUES
                    ('00000000-0000-0000-0000-000000000001', 'dup'),
                    ('00000000-0000-0000-0000-000000000001', 'dup');
                GRANT USAGE ON SCHEMA "{schema}" TO mt_app;
                GRANT SELECT ON "{schema}"."BrokenLookup" TO mt_app;
                """, admin)) await setup.ExecuteNonQueryAsync(ct);

            var conflict = await Assert.ThrowsAsync<PostgresException>(async () =>
            {
                await using var build = new NpgsqlCommand(
                    $"""CREATE UNIQUE INDEX CONCURRENTLY "IX_BrokenLookup_Code" ON "{schema}"."BrokenLookup" ("TenantId", "Code")""",
                    admin);
                await build.ExecuteNonQueryAsync(ct);
            });
            Assert.Equal(PostgresErrorCodes.UniqueViolation, conflict.SqlState);

            await using var runtime = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, Guid.NewGuid(), ct);
            var indexed = await RequestSqlRecorder.IndexedColumnsAsync(runtime, null, ct);
            Assert.DoesNotContain(indexed, entry => entry.Key == $"{schema}.\"BrokenLookup\"" && entry.Value.Contains("Code"));
        }
        finally
        {
            await using var drop = new NpgsqlCommand($"""DROP SCHEMA IF EXISTS "{schema}" CASCADE""", admin);
            await drop.ExecuteNonQueryAsync(ct);
        }
    }

    [Fact]
    public async Task An_untaken_inbox_partial_index_serves_unassigned_chats_and_flags_general_inbox_queries()
    {
        var ct = TestContext.Current.CancellationToken;
        var tenantId = Guid.NewGuid();
        await using var connection = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, tenantId, ct);
        await using (var setup = new NpgsqlCommand("""
            CREATE TEMP TABLE "Probe852Chats" (
                "TenantId" uuid NOT NULL,
                "Id" uuid NOT NULL,
                "Inbox" varchar(60) NOT NULL,
                "AssigneeUserId" uuid,
                "LastMessageAtUtc" timestamptz NOT NULL,
                PRIMARY KEY ("TenantId", "Id")
            );
            CREATE INDEX ON "Probe852Chats" ("TenantId", "Inbox", "LastMessageAtUtc", "Id") WHERE "AssigneeUserId" IS NULL;
            SET enable_seqscan = off;
            """, connection)) await setup.ExecuteNonQueryAsync(ct);

        var indexed = await RequestSqlRecorder.IndexedColumnsAsync(connection, null, ct);
        var table = Assert.Single(indexed, entry => entry.Key.EndsWith(".\"Probe852Chats\"", StringComparison.Ordinal)).Key;
        Assert.DoesNotContain("Inbox", indexed[table]);
        var growing = new HashSet<string>(StringComparer.Ordinal) { table };

        await using var withoutUntaken = new NpgsqlCommand($$"""
            EXPLAIN (FORMAT JSON, VERBOSE)
            SELECT c."Id" FROM "Probe852Chats" AS c
            WHERE c."TenantId" = '{{tenantId:D}}' AND c."Inbox" = 'Customers'
            ORDER BY c."LastMessageAtUtc" DESC, c."Id" DESC LIMIT 100
            """, connection);
        var generalPlan = (string)(await withoutUntaken.ExecuteScalarAsync(ct))!;
        Assert.Equal([table], GrowingTableIndexPlan.FullReads(generalPlan, growing, indexed));

        await using var withUntaken = new NpgsqlCommand($$"""
            EXPLAIN (FORMAT JSON, VERBOSE)
            SELECT c."Id" FROM "Probe852Chats" AS c
            WHERE c."TenantId" = '{{tenantId:D}}' AND c."Inbox" = 'Customers' AND c."AssigneeUserId" IS NULL
            ORDER BY c."LastMessageAtUtc" DESC, c."Id" DESC LIMIT 100
            """, connection);
        var untakenPlan = (string)(await withUntaken.ExecuteScalarAsync(ct))!;
        Assert.Empty(GrowingTableIndexPlan.FullReads(untakenPlan, growing, indexed));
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

    /// <summary>
    /// Las lecturas enteras del 2026-12-13, cada una con motivo y condición de retiro (KAN-845 y KAN-852). La línea base solo puede
    /// sacar entradas de acá.
    /// </summary>
    private static readonly Dictionary<string, (string[] Tables, string Reason, string RetireWhen)> Frozen = new(StringComparer.Ordinal)
    {
        ["GET /api/me/assistant/conversations"] = (
            ["tenant.\"AssistantConversations\""],
            "Filtra AssistantConversations por OwnerUserId y Access con índice solo en AssistantConversationActivities.",
            "Agregar índice compuesto (TenantId, OwnerUserId, Access) en AssistantConversations o entrar por Activity (KAN-845)."),
        ["GET /api/organization/assistant/conversations"] = (
            ["tenant.\"AssistantConversations\""],
            "Filtra AssistantConversations por OwnerUserId y Access con índice solo en AssistantConversationActivities.",
            "Agregar índice compuesto (TenantId, OwnerUserId, Access) en AssistantConversations o entrar por Activity (KAN-845)."),
        ["GET /api/organization/forms/pending"] = (
            ["tenant.\"FormRecords\""],
            "Filtra FormRecords por State = 'PendingApproval' sin índice por estado a nivel organización.",
            "Agregar índice parcial (TenantId, …) WHERE State = 'PendingApproval' en FormRecords (KAN-845)."),
        ["GET /api/platform/assistant/conversations"] = (
            ["platform.\"PlatformAssistantConversations\"", "platform.\"PlatformAssistantMessages\""],
            "PlatformAssistantConversations solo tiene PK (Id) sin índice por OwnerUserId, y el lote de 100 conversaciones sobre 110 mensajes barre PlatformAssistantMessages.",
            "Indexar PlatformAssistantConversations por OwnerUserId (o entrar por PlatformAssistantConversationActivities) y acotar la lectura de PlatformAssistantMessages (KAN-845)."),
        ["GET /api/platform/whatsapp/conversations/{id}/transfer-options/people"] = (
            ["platform.\"PlatformWhatsAppChats\""],
            "ListTakenCountsAsync agrupa PlatformWhatsAppChats por AssigneeUserId IS NOT NULL y la tabla solo tiene el índice parcial opuesto IX_PlatformWhatsAppChats_Untaken (AssigneeUserId IS NULL).",
            "Agregar índice por AssigneeUserId WHERE AssigneeUserId IS NOT NULL en PlatformWhatsAppChats (KAN-845)."),
    };

    [Fact]
    public void The_baseline_only_takes_out_frozen_entries_and_its_ceiling_follows_it()
    {
        var extra = GrowingTableIndexPlan.Baseline
            .SelectMany(entry => entry.Value.Select(table => (Route: entry.Key, Table: table)))
            .Where(entry => !Frozen.TryGetValue(entry.Route, out var frozen) || !frozen.Tables.Contains(entry.Table, StringComparer.Ordinal))
            .Select(entry => $"{entry.Route} → {entry.Table}")
            .ToArray();
        Assert.True(extra.Length == 0, $"La línea base de GrowingTableIndexPlan no se agranda: {string.Join("; ", extra)}.");
        var undocumented = GrowingTableIndexPlan.Baseline.Keys
            .Where(route => !Frozen.TryGetValue(route, out var frozen)
                || string.IsNullOrWhiteSpace(frozen.Reason)
                || string.IsNullOrWhiteSpace(frozen.RetireWhen))
            .ToArray();
        Assert.Empty(undocumented);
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
