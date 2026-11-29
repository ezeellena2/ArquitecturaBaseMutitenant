using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Api;

/// <summary>
/// El worker que borra las claves vencidas, en una base sin trabajos de fondo: con la <see cref="ApiFactory"/> compartida,
/// su copia de fondo borra con el reloj real todo lo vencido de la tabla en el medio de la prueba (KAN-122).
/// </summary>
[Collection(ManualJobsGroup.Name)]
public sealed class IdempotencyCleanupTests(ManualJobsFixture fixture)
{
    /// <summary>Lejos del reloj real: nada de lo vigente de la prueba vence mientras corre, aunque la mire otro reloj.</summary>
    private static readonly DateTime NowUtc = new(2100, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Cleanup_expires_keys_after_24_hours_and_the_same_key_can_be_reserved_again()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var store = new IdempotencyStore(fixture.Factory.ConnectionString, clock);
        var key = Guid.NewGuid();
        var ct = TestContext.Current.CancellationToken;

        var first = await store.ReserveAsync(null, Guid.Empty, key, "hash", "/test/idempotency/create", ct);
        Assert.Equal(IdempotencyReservationState.Reserved, first.State);

        clock.Advance(TimeSpan.FromHours(24));
        var worker = new IdempotencyCleanupWorker(store, clock,
            NullLogger<IdempotencyCleanupWorker>.Instance);
        Assert.True(await worker.CleanupOnceAsync(ct) >= 1);

        var second = await store.ReserveAsync(null, Guid.Empty, key, "hash", "/test/idempotency/create", ct);
        Assert.Equal(IdempotencyReservationState.Reserved, second.State);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public async Task Cleanup_deletes_expired_keys_in_bounded_batches_skipping_locked_rows_and_preserving_active_keys()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(NowUtc, TimeSpan.Zero));
        // Sin SKIP LOCKED, el borrado esperaría para siempre la fila tomada: el tope de la espera hace fallar la prueba.
        var store = new IdempotencyStore(new NpgsqlConnectionStringBuilder(fixture.Factory.ConnectionString)
        {
            Options = "-c lock_timeout=5000",
        }.ConnectionString, clock);
        var worker = new IdempotencyCleanupWorker(store, clock, NullLogger<IdempotencyCleanupWorker>.Instance);
        var route = $"/test/idempotency/cleanup-batch-{Guid.NewGuid():N}";
        var ct = TestContext.Current.CancellationToken;

        await using var setupConnection = new NpgsqlConnection(fixture.Factory.ConnectionString);
        await setupConnection.OpenAsync(ct);

        try
        {
            // Las vencidas, las más viejas de la tabla, así el primer lote toma solo las de la prueba.
            await using (var seed = new NpgsqlCommand("""
                INSERT INTO platform."IdempotencyKeys"
                    ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc")
                SELECT gen_random_uuid(), NULL, gen_random_uuid(), gen_random_uuid(), 'hash', @route,
                       TIMESTAMPTZ '2018-01-01T00:00:00Z',
                       TIMESTAMPTZ '2018-01-02T00:00:00Z' + make_interval(secs => series)
                FROM generate_series(1, 12000) AS series;

                INSERT INTO platform."IdempotencyKeys"
                    ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc")
                SELECT gen_random_uuid(), NULL, gen_random_uuid(), gen_random_uuid(), 'hash', @route,
                       @now, @activeExpires
                FROM generate_series(1, 100);
                """, setupConnection))
            {
                seed.Parameters.AddWithValue("route", route);
                seed.Parameters.AddWithValue("now", NowUtc);
                seed.Parameters.AddWithValue("activeExpires", NowUtc.AddHours(24));
                await seed.ExecuteNonQueryAsync(ct);
            }

            await using (var lockConnection = new NpgsqlConnection(fixture.Factory.ConnectionString))
            {
                await lockConnection.OpenAsync(ct);
                await using var lockTransaction = await lockConnection.BeginTransactionAsync(ct);
                await using (var lockOne = new NpgsqlCommand("""
                    SELECT "Id" FROM platform."IdempotencyKeys"
                    WHERE "Route" = @route AND "ExpiresAtUtc" <= @now
                    ORDER BY "ExpiresAtUtc"
                    LIMIT 1
                    FOR UPDATE
                    """, lockConnection, lockTransaction))
                {
                    lockOne.Parameters.AddWithValue("route", route);
                    lockOne.Parameters.AddWithValue("now", NowUtc);
                    Assert.IsType<Guid>(await lockOne.ExecuteScalarAsync(ct));
                }

                var singleBatchDeleted = await store.CleanupExpiredAsync(
                    IdempotencyStore.CleanupBatchSize, maxBatches: 1, ct);
                Assert.Equal(IdempotencyStore.CleanupBatchSize, singleBatchDeleted);
                Assert.Equal(7_000L, await CountByRouteAsync(setupConnection, route, expiredOnly: true, ct));
                Assert.Equal(100L, await CountByRouteAsync(setupConnection, route, expiredOnly: false, ct) - 7_000L);

                var drainedUnlocked = await worker.CleanupOnceAsync(ct);
                Assert.True(drainedUnlocked >= 6_999);
                Assert.Equal(1L, await CountByRouteAsync(setupConnection, route, expiredOnly: true, ct));
                Assert.Equal(101L, await CountByRouteAsync(setupConnection, route, expiredOnly: false, ct));

                await lockTransaction.RollbackAsync(ct);
            }

            var finalCleanup = await worker.CleanupOnceAsync(ct);
            Assert.True(finalCleanup >= 1);
            Assert.Equal(0L, await CountByRouteAsync(setupConnection, route, expiredOnly: true, ct));
            Assert.Equal(100L, await CountByRouteAsync(setupConnection, route, expiredOnly: false, ct));
        }
        finally
        {
            await using var cleanup = new NpgsqlCommand(
                "DELETE FROM platform.\"IdempotencyKeys\" WHERE \"Route\" = @route", setupConnection);
            cleanup.Parameters.AddWithValue("route", route);
            await cleanup.ExecuteNonQueryAsync(ct);
        }
    }

    private static async Task<long> CountByRouteAsync(
        NpgsqlConnection connection, string route, bool expiredOnly, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(expiredOnly
            ? "SELECT count(*) FROM platform.\"IdempotencyKeys\" WHERE \"Route\" = @route AND \"ExpiresAtUtc\" <= @now"
            : "SELECT count(*) FROM platform.\"IdempotencyKeys\" WHERE \"Route\" = @route", connection);
        command.Parameters.AddWithValue("route", route);
        if (expiredOnly) command.Parameters.AddWithValue("now", NowUtc);
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}
