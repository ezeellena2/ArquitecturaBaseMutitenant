using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed partial class FileTransportCutoverTests
{
    private static async Task MeasureLeaseCheckAsync(ApiFactory app, IServiceProvider services, string channel, CancellationToken ct)
    {
        await using var stats = NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(app.BootstrapConnectionString)
        {
            Database = app.DatabaseName,
        }.ConnectionString);
        await using var extension = stats.CreateCommand("CREATE EXTENSION pg_stat_statements");
        await extension.ExecuteNonQueryAsync(ct);
        await using var setup = stats.CreateCommand("""
            INSERT INTO platform."OutboxMessages"
                ("Id","Channel","EncryptedPayload","Status","Attempts","CreatedAtUtc","NextAttemptAtUtc","Priority","LastErrorCode")
            SELECT gen_random_uuid(),$1,'','Failed',5,now()-interval '1 day',NULL,1,'Test.Transport.Rejected'
            FROM generate_series(1,50000)
            """);
        setup.Parameters.AddWithValue(channel);
        Assert.Equal(50000, await setup.ExecuteNonQueryAsync(ct));
        await using var analyze = stats.CreateCommand("""ANALYZE platform."OutboxMessages" """);
        await analyze.ExecuteNonQueryAsync(ct);
        const int passes = 60;
        var baseline = await SampleAsync("original", false);
        var checkedCalls = await SampleAsync("control", true);
        await using var index = stats.CreateCommand("""
            CREATE INDEX probe_active_lease ON platform."OutboxMessages" ("Channel","LeaseExpiresAtUtc")
            WHERE "LeaseId" IS NOT NULL;
            ANALYZE platform."OutboxMessages";
            """);
        await index.ExecuteNonQueryAsync(ct);
        var indexedCalls = await SampleAsync("índice", true);
        Assert.Equal(baseline + passes, checkedCalls);
        Assert.Equal(checkedCalls, indexedCalls);

        async Task<long> SampleAsync(string phase, bool enabled)
        {
            await RunAsync(enabled);
            await using var reset = stats.CreateCommand("SELECT pg_stat_statements_reset()");
            await reset.ExecuteNonQueryAsync(ct);
            var timer = Stopwatch.StartNew();
            for (int i = 0; i < passes; i++) await RunAsync(enabled);
            timer.Stop();
            await using var read = stats.CreateCommand("""
                SELECT sum(calls)::bigint, round(sum(total_exec_time)::numeric,2), sum(shared_blks_hit),
                    sum(shared_blks_read), sum(wal_bytes),
                    coalesce(sum(calls) FILTER (WHERE guard),0)::bigint,
                    round(coalesce(sum(total_exec_time) FILTER (WHERE guard),0)::numeric,2),
                    coalesce(sum(shared_blks_hit) FILTER (WHERE guard),0)
                FROM (SELECT *,query LIKE '%LeaseExpiresAtUtc%' AND query NOT LIKE '%NextAttemptAtUtc%' AS guard
                      FROM pg_stat_statements WHERE userid='mt_app'::regrole AND toplevel
                      AND query LIKE '%OutboxMessages%') q
                """);
            await using var rows = await read.ExecuteReaderAsync(ct);
            Assert.True(await rows.ReadAsync(ct));
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{phase} wall={timer.ElapsedMilliseconds} ms calls={rows[0]} sql_ms={rows[1]} hits={rows[2]} reads={rows[3]} wal={rows[4]} check={rows[5]} check_ms={rows[6]} check_hits={rows[7]}");
            Assert.Equal(enabled ? passes : 0, rows.GetInt64(5));
            return rows.GetInt64(0);
        }

        async Task RunAsync(bool enabled)
        {
            await using var scope = services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var check = new LeaseCheck(sp.GetRequiredService<IOutboxDrainService>(),
                sp.GetRequiredService<ApplicationDbContext>(), sp.GetRequiredService<TimeProvider>(), channel, enabled);
            Assert.True((await check.ConsumeAsync(new DrainOutbox(), ct)).IsSuccess);
        }
    }
}
