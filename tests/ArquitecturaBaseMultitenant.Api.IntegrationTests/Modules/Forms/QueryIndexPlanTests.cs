using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.Forms;

[Collection(ApiTestGroup.Name)]
public sealed class QueryIndexPlanTests(ApiFactory factory)
{
    [Fact]
    public async Task Catalog_form_and_record_lists_use_an_index_with_volume_and_the_runtime_role()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var fixture = new FormListQueryFixture(factory);
        await fixture.SeedAsync(factory, ct);
        await using (var admin = new NpgsqlConnection(factory.AdminConnectionString))
        {
            await admin.OpenAsync(ct);
            await using var analyze = new NpgsqlCommand("""
                ANALYZE tenant."FormCatalogs"; ANALYZE tenant."FormDefinitions";
                ANALYZE tenant."FormDefinitionStates"; ANALYZE tenant."FormRecords";
                """, admin);
            await analyze.ExecuteNonQueryAsync(ct);
        }

        await using var runtime = await RuntimeRoleConnection.OpenAsync(factory.RuntimeConnectionString, fixture.TenantId, ct);
        foreach (var list in fixture.Lists)
        {
            await fixture.AssertPageAsync(list, 10, ct);
            var reads = fixture.Recorder.Take().Where(read => read.Sql.Contains($"tenant.\"{list.Table}\"", StringComparison.Ordinal)).ToArray();
            Assert.NotEmpty(reads);

            foreach (var read in reads)
            {
                await using var explain = new NpgsqlCommand("EXPLAIN (FORMAT JSON) " + read.Sql, runtime);
                foreach (var parameter in read.Parameters) explain.Parameters.Add(parameter.Clone());
                using var json = JsonDocument.Parse((string)(await explain.ExecuteScalarAsync(ct))!);
                var scans = Nodes(json.RootElement[0].GetProperty("Plan")).Where(node =>
                    node.TryGetProperty("Relation Name", out var relation) && relation.GetString() == list.Table).ToArray();
                Assert.NotEmpty(scans);
                Assert.All(scans, node =>
                {
                    var kind = node.GetProperty("Node Type").GetString();
                    Assert.True(kind is "Index Scan" or "Index Only Scan" or "Bitmap Heap Scan",
                        $"{list.Path}: {list.Table} se leyó con {kind}.\n{read.Sql}");
                });
            }
        }
    }

    private static IEnumerable<JsonElement> Nodes(JsonElement node) =>
        node.TryGetProperty("Plans", out var children)
            ? [node, .. children.EnumerateArray().SelectMany(Nodes)]
            : [node];
}
