using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Infrastructure.Caching;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Persistence;

/// <summary>
/// Al apagar, el contenedor puede cerrar la conexión a Redis antes de que un trabajo de fondo suelte su lugar exclusivo
/// (pasó en CI al descartar una <c>WebApplicationFactory</c>: el worker de plantillas de WhatsApp lo soltaba en su
/// <c>StopAsync</c>). Ni la renovación ni la liberación pueden romper el apagado: sin conexión, el lugar vence solo.
/// </summary>
public sealed class RedisExclusiveSlotsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Releasing_a_slot_after_the_connection_was_closed_does_not_throw()
    {
        var (connection, slots, _, _) = await NewSlotsAsync();
        var slot = await slots.TryTakeAsync("shutdown", Guid.NewGuid(), Ct);
        Assert.NotNull(slot);

        await connection.DisposeAsync();

        await slot.DisposeAsync();
    }

    [Fact]
    public async Task Losing_the_redis_key_makes_renew_return_zero_signals_lease_lost_logs_a_warning_and_stops_renewing()
    {
        var (connection, slots, clock, logger) = await NewSlotsAsync();
        var holderId = Guid.NewGuid();
        var slot = await slots.TryTakeAsync("upload", holderId, Ct);
        Assert.NotNull(slot);
        Assert.False(slot.IsLeaseLost);
        Assert.False(slot.LeaseLost.IsCancellationRequested);

        var multiplexer = await connection.GetAsync();
        var server = multiplexer.GetServers().Single();
        var key = Assert.Single(server.Keys(pattern: $"*{{slot}}:upload:{holderId:N}"));
        Assert.True(await multiplexer.GetDatabase().KeyDeleteAsync(key));

        await WaitForAsync(() =>
        {
            if (slot.IsLeaseLost) return true;
            clock.Advance(RedisExclusiveSlots.RenewEvery);
            return false;
        });

        Assert.True(slot.IsLeaseLost);
        Assert.True(slot.LeaseLost.IsCancellationRequested);
        Assert.Single(
            logger.Collector.GetSnapshot(),
            record => record.Message.Contains("Exclusive slot lease was lost in Redis", StringComparison.Ordinal));

        // La renovación ya frenó: avanzar más ciclos no emite nuevas advertencias, y DisposeAsync sigue siendo seguro.
        clock.Advance(RedisExclusiveSlots.RenewEvery);
        clock.Advance(RedisExclusiveSlots.RenewEvery);
        await Task.Delay(TimeSpan.FromMilliseconds(50), Ct);
        Assert.Single(
            logger.Collector.GetSnapshot(),
            record => record.Message.Contains("Exclusive slot lease was lost in Redis", StringComparison.Ordinal));

        await slot.DisposeAsync();
        await connection.DisposeAsync();
    }

    [Fact]
    public async Task A_renewal_after_the_connection_was_closed_stops_renewing_and_the_slot_still_releases()
    {
        var (connection, slots, clock, logger) = await NewSlotsAsync();
        var slot = await slots.TryTakeAsync("shutdown", Guid.NewGuid(), Ct);
        Assert.NotNull(slot);

        await connection.DisposeAsync();
        // La renovación arranca en otro hilo: se adelanta el reloj hasta que intente renovar con la conexión cerrada.
        await WaitForAsync(() =>
        {
            if (logger.Collector.GetSnapshot().Any(record =>
                    record.Message.StartsWith("Exclusive slot renewal failed", StringComparison.Ordinal))) return true;
            clock.Advance(RedisExclusiveSlots.RenewEvery);
            return false;
        });

        await slot.DisposeAsync();
    }

    private static async Task<(RedisConnection Connection, RedisExclusiveSlots Slots, FakeTimeProvider Clock,
        FakeLogger<RedisExclusiveSlots> Logger)> NewSlotsAsync()
    {
        var options = Options.Create(new CacheOptions
        {
            Environment = "slots-" + Guid.NewGuid().ToString("N")[..8],
            ConnectionString = await SharedRedis.ConnectionStringAsync(),
        });
        var connection = new RedisConnection(options);
        var clock = new FakeTimeProvider(DateTimeOffset.UnixEpoch);
        var logger = new FakeLogger<RedisExclusiveSlots>();
        return (connection, new RedisExclusiveSlots(connection, options, new LocalExclusiveSlots(), clock, logger), clock, logger);
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (!condition()) await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
    }
}
