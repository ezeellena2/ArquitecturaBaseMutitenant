using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// Al arrancar, una copia busca qué organizaciones tienen difusiones sin terminar (trabajo 12). Casi todas las de la tabla ya salieron, y no hace
/// falta leerlas: cada arranque tardaría más que el anterior. Se mira el plan real de la función, con <c>auto_explain</c>. Desde cerca de una
/// cancelada o vencida de cada diez, PostgreSQL puede preferir leerlas todas en orden: medido, unos 290 ms con medio millón.
/// </summary>
public sealed class WhatsAppOpenBroadcastIndexTests
{
    private const int Organizations = 200;
    private const int SentEach = 100;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_startup_search_finds_every_open_broadcast_without_reading_the_ones_that_went_out()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var plans = new List<string>();
        await using var context = await CleanupIndexPlanTests.ExplainingContextAsync(isolated, plans);
        // Sin sembrar sus organizaciones ni sus plantillas: acá importa qué encuentra y cuánto lee. La 40 y la 50 terminaron con algo en la cola.
        await context.Database.ExecuteSqlAsync($"""
            SET session_replication_role = replica;
            INSERT INTO tenant."WhatsAppBroadcasts" ("TenantId", "Id", "AudienceKind", "CreatedAtUtc", "EstimatedCostAmount", "EstimatedCostCurrency",
                "Name", "Recipients", "Status", "PausedReason", "TemplateId", "TemplateName", "Variables")
            SELECT ('00000000-0000-0000-0000-' || lpad(organization::text, 12, '0'))::uuid, gen_random_uuid(), 'AllAccepting', now(), 0, 'ARS', 'Promo', 1,
                status, reason, gen_random_uuid(), 'promo', '[]'
            FROM (SELECT organization, 'Sent', NULL FROM generate_series(1, {Organizations}) AS organization, generate_series(1, {SentEach})
                  UNION ALL VALUES (10, 'Scheduled', NULL), (20, 'Sending', NULL), (30, 'Paused', 'ChannelRestricted'), (40, 'Paused', 'WindowExpired'),
                      (50, 'Cancelled', NULL), (60, 'Paused', 'WindowExpired'), (70, 'Cancelled', NULL)) AS broadcasts(organization, status, reason);
            INSERT INTO tenant."WhatsAppBroadcastRecipients" ("TenantId", "Id", "BroadcastId", "CustomerId", "WaId", "Status", "ChangedAtUtc")
            SELECT "TenantId", gen_random_uuid(), "Id", gen_random_uuid(), '+5491100000000', CASE WHEN "Status" = 'Sent' THEN 'Read'
                WHEN "TenantId"::text LIKE '%40' OR "TenantId"::text LIKE '%50' THEN 'Queued' ELSE 'Pending' END, now()
            FROM tenant."WhatsAppBroadcasts";
            ANALYZE tenant."WhatsAppBroadcasts";
            ANALYZE tenant."WhatsAppBroadcastRecipients";
            SET enable_seqscan = off;
            SET auto_explain.log_nested_statements = on;
            """, Ct);
        plans.Clear();

        var all = await SearchAsync(after: null, limit: 100);
        var page = await SearchAsync(after: 20, limit: 2);
        Assert.Equal([10, 20, 30, 40, 50], all);
        Assert.Equal([30, 40], page);

        var searches = plans.Where(plan => plan.Contains("WhatsAppBroadcasts", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, searches.Length);
        // Solo las siete que no salieron.
        Assert.All(searches, plan => Assert.InRange(RowsRead(plan), 1, 7));

        async Task<int[]> SearchAsync(int? after, int limit)
        {
            Guid? position = after is { } organization ? Guid.Parse($"00000000-0000-0000-0000-{organization:D12}") : null;
            var found = await context.Database.SqlQuery<Guid>(
                $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_open_broadcasts({position}, {limit}) AS id""").ToArrayAsync(Ct);
            return [.. found.Select(id => int.Parse(id.ToString()[24..], CultureInfo.InvariantCulture))];
        }
    }

    private static double RowsRead(string notice)
    {
        using var plan = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
        return CleanupIndexPlanTests.Nodes(plan.RootElement.GetProperty("Plan"))
            .Where(node => node.TryGetProperty("Relation Name", out var relation) && relation.GetString() == "WhatsAppBroadcasts")
            .Sum(node => node.GetProperty("Actual Loops").GetDouble() * (node.GetProperty("Actual Rows").GetDouble()
                + Removed(node, "Rows Removed by Filter") + Removed(node, "Rows Removed by Index Recheck")));

        static double Removed(JsonElement node, string name) => node.TryGetProperty(name, out var removed) ? removed.GetDouble() : 0;
    }
}
