using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Idempotency;
using Microsoft.Extensions.DependencyInjection;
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
        var job = Job(store);
        await job.RunAsync(ct);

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
        var job = Job(store);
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

                var singleBatchDeleted = await store.CleanupExpiredAsync(IdempotencyStore.CleanupBatchSize, ct);
                Assert.Equal(IdempotencyStore.CleanupBatchSize, singleBatchDeleted);
                Assert.Equal(7_000L, await CountByRouteAsync(setupConnection, route, expiredOnly: true, ct));
                Assert.Equal(100L, await CountByRouteAsync(setupConnection, route, expiredOnly: false, ct) - 7_000L);

                var drainedUnlocked = await job.CleanupOnceAsync(ct);
                Assert.True(drainedUnlocked >= 6_999);
                Assert.Equal(1L, await CountByRouteAsync(setupConnection, route, expiredOnly: true, ct));
                Assert.Equal(101L, await CountByRouteAsync(setupConnection, route, expiredOnly: false, ct));

                await lockTransaction.RollbackAsync(ct);
            }

            var finalCleanup = await job.CleanupOnceAsync(ct);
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

    [Theory]
    [InlineData(false, IdempotencyReservationState.Reserved)]
    [InlineData(true, IdempotencyReservationState.InProgress)]
    public async Task A_reservation_released_in_the_middle_of_another_one_never_fails_the_request(
        bool releasedEveryTime, IdempotencyReservationState expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var suffix = Guid.NewGuid().ToString("N");
        var route = $"/test/idempotency/released-{suffix}";
        var key = Guid.NewGuid();
        // La reserva de la otra petición, con una fecha que la distingue de la que hace esta prueba.
        var held = $"""
            INSERT INTO platform."IdempotencyKeys" ("Id", "TenantId", "UserId", "Key", "BodyHash", "Route", "CreatedAtUtc", "ExpiresAtUtc")
            VALUES (gen_random_uuid(), NULL, '{Guid.Empty}', '{key}', 'hash', '{route}',
                    TIMESTAMPTZ '2000-01-01T00:00:00Z', TIMESTAMPTZ '2999-01-01T00:00:00Z')
            ON CONFLICT DO NOTHING
            """;
        await using var setup = new NpgsqlConnection(fixture.Factory.AdminConnectionString);
        await setup.OpenAsync(ct);
        // Los disparadores hacen de la otra petición: la fila está al intentar insertar y ya no al leerla. Actúan solo en la
        // conexión marcada de esta prueba.
        var triggers = $"""
            CREATE FUNCTION public.test_release_{suffix}() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER AS $$
            BEGIN
              IF current_setting('test.race', true) = '{suffix}' THEN
                DELETE FROM platform."IdempotencyKeys" WHERE "Route" = '{route}' AND "CreatedAtUtc" = TIMESTAMPTZ '2000-01-01T00:00:00Z';
              END IF;
              RETURN NULL;
            END $$;
            CREATE TRIGGER test_release_{suffix} AFTER INSERT ON platform."IdempotencyKeys"
              FOR EACH STATEMENT WHEN (pg_trigger_depth() = 0) EXECUTE FUNCTION public.test_release_{suffix}();
            """;
        if (releasedEveryTime)
            triggers += $"""

                CREATE FUNCTION public.test_hold_{suffix}() RETURNS trigger LANGUAGE plpgsql SECURITY DEFINER AS $$
                BEGIN
                  IF current_setting('test.race', true) = '{suffix}' THEN
                    {held};
                  END IF;
                  RETURN NULL;
                END $$;
                CREATE TRIGGER test_hold_{suffix} BEFORE INSERT ON platform."IdempotencyKeys"
                  FOR EACH STATEMENT WHEN (pg_trigger_depth() = 0) EXECUTE FUNCTION public.test_hold_{suffix}();
                """;
        await ExecuteAsync(setup, triggers, ct);
        try
        {
            if (!releasedEveryTime) await ExecuteAsync(setup, held, ct);
            var store = new IdempotencyStore(new NpgsqlConnectionStringBuilder(fixture.Factory.ConnectionString)
            {
                Options = $"-c test.race={suffix}",
            }.ConnectionString, TimeProvider.System);

            var reservation = await store.ReserveAsync(null, Guid.Empty, key, "hash", route, ct);

            Assert.Equal(expected, reservation.State);
        }
        finally
        {
            await ExecuteAsync(setup, $"""
                DROP FUNCTION public.test_release_{suffix}() CASCADE;
                DROP FUNCTION IF EXISTS public.test_hold_{suffix}() CASCADE;
                DELETE FROM platform."IdempotencyKeys" WHERE "Route" = '{route}';
                """, ct);
        }
    }

    private IdempotencyCleanupJob Job(IIdempotencyStore store) =>
        ActivatorUtilities.CreateInstance<IdempotencyCleanupJob>(fixture.Factory.Services, store);

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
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
