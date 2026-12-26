using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

/// <summary>
/// El cupo diario se cuenta con el lock de la organización tomado, así que no puede tardar más por todo lo que ya mandó. Se mira el plan real de la
/// consulta que arma el lector (<c>auto_explain</c> en su conexión), con miles de destinatarios de otros días.
/// </summary>
public sealed class WhatsAppBroadcastPlaceIndexTests
{
    private const int Recent = 100;
    private const int Old = 20_000;
    private static readonly DateTime NowUtc = new(2026, 12, 26, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_daily_limit_is_counted_without_reading_the_history_of_the_organization()
    {
        await using var isolated = new ApiFactory { ManualDispatch = true };
        await isolated.InitializeAsync();
        var tenantId = Guid.NewGuid();
        var superuser = new NpgsqlConnectionStringBuilder(isolated.BootstrapConnectionString) { Database = isolated.DatabaseName }.ConnectionString;
        await using (var connection = new NpgsqlConnection(superuser))
        {
            await connection.OpenAsync(Ct);
            // Sin sembrar su organización ni su difusión: acá solo importa cuántas filas mira la cuenta.
            await using var seed = new NpgsqlCommand("""
                SET session_replication_role = replica;
                INSERT INTO tenant."WhatsAppBroadcastRecipients" ("TenantId", "Id", "BroadcastId", "CustomerId", "WaId", "Status", "QueuedAtUtc",
                    "SentAtUtc", "ChangedAtUtc", "ScheduleRevision")
                SELECT @tenant, gen_random_uuid(), @broadcast, gen_random_uuid(), '+5491100000000', 'Sent', at, at + interval '1 second', at, 1
                FROM (SELECT @now - series * interval '1 second' - CASE WHEN series > @recent THEN interval '2 days' ELSE interval '1 hour' END AS at
                      FROM generate_series(1, @recent + @old) AS series) AS places;
                ANALYZE tenant."WhatsAppBroadcastRecipients";
                """, connection);
            seed.Parameters.AddWithValue("tenant", tenantId);
            seed.Parameters.AddWithValue("broadcast", Guid.NewGuid());
            seed.Parameters.AddWithValue("now", NowUtc);
            seed.Parameters.AddWithValue("recent", Recent);
            seed.Parameters.AddWithValue("old", Old);
            await seed.ExecuteNonQueryAsync(Ct);
        }

        var tenant = new TenantContext();
        ((Application.Interfaces.Integrations.Request.ITenantAccessInitializer)tenant).SetFromAccess(tenantId, TenantKind.Business);
        var plans = new List<string>();
        await using var context = await CleanupIndexPlanTests.ExplainingContextAsync(isolated, plans, tenant);
        var reader = new WhatsAppBroadcastReader(context, tenant, new NoValidity(), TimeProvider.System);
        var sinceUtc = NowUtc.AddHours(-24);

        Assert.Equal(Recent, await reader.CountContactsSentSinceAsync(sinceUtc, Ct));
        // El que lo tomó hace más lo suelta primero; con tres de más, hace falta que lo suelten cuatro.
        var oldest = NowUtc.AddHours(-1).AddSeconds(1 - Recent);
        Assert.Equal(oldest, await reader.FindPlaceReleaseAsync(sinceUtc, 0, Ct));
        Assert.Equal(oldest.AddSeconds(3), await reader.FindPlaceReleaseAsync(sinceUtc, 3, Ct));
        Assert.Null(await reader.FindPlaceReleaseAsync(sinceUtc, Recent, Ct));

        var counted = plans.Where(plan => plan.Contains("WhatsAppBroadcastRecipients", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, counted.Length);
        Assert.All(counted, notice =>
        {
            using var document = JsonDocument.Parse(notice[notice.IndexOf('{', StringComparison.Ordinal)..]);
            var scan = Assert.Single(CleanupIndexPlanTests.Nodes(document.RootElement.GetProperty("Plan")),
                node => node.TryGetProperty("Relation Name", out _));
            Assert.NotEqual("Seq Scan", scan.GetProperty("Node Type").GetString());
            var read = (scan.GetProperty("Actual Rows").GetDouble() + Removed("Rows Removed by Filter") + Removed("Rows Removed by Index Recheck"))
                * scan.GetProperty("Actual Loops").GetDouble();
            Assert.True(read <= Recent, $"Miró {read} filas:\n{scan}");

            double Removed(string name) => scan.TryGetProperty(name, out var removed) ? removed.GetDouble() : 0;
        });
    }

    private sealed class NoValidity : IOutboxValidityPolicy
    {
        public ValueTask<OutboxValidityPeriods> GetPeriodsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
