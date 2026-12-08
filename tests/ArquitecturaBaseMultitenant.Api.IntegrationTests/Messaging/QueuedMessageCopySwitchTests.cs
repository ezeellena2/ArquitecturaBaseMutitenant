using System.Globalization;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// KAN-422 (trabajos-de-fondo, «Varias copias»): una copia con el interruptor de un mensaje apagado (como
/// <c>Messaging:Outbox:DrainInBackground=false</c> o <c>WhatsApp:ProcessInboundInBackground=false</c>) no confirma la señal sin
/// hacer nada: se la devuelve a la cola compartida para una copia que la consume, y deja de devolverla pasado el tope.
/// </summary>
public sealed class QueuedMessageCopySwitchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Identity = "probe.copy-switch";
    private static readonly TimeSpan WaitDeadline = TimeSpan.FromSeconds(15);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_copy_that_does_not_consume_hands_the_message_back_and_stops_after_the_limit()
    {
        var offState = new CopySwitchProbeState();
        await using var offCopy = CreateHost(offState, consumesHere: false, handBacks: 3);
        using var _ = offCopy.CreateClient();
        var before = await CountReceivedAsync();

        await SendAsync(offCopy.Services, new CopySwitchProbeMessage(null, Guid.NewGuid()));

        // El sobre original y sus tres devoluciones pasan por la cola; ninguno llega al consumidor de esta copia.
        await WaitForReceivedAsync(before + 4);
        await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        Assert.Equal(before + 4, await CountReceivedAsync());
        Assert.Equal(0, offState.Calls);
    }

    [Fact]
    public async Task A_message_taken_by_a_copy_that_does_not_consume_it_reaches_the_copy_that_does()
    {
        var offState = new CopySwitchProbeState();
        var onState = new CopySwitchProbeState();
        await using var offCopy = CreateHost(offState, consumesHere: false, handBacks: 64);
        await using var onCopy = CreateHost(onState, consumesHere: true, handBacks: 64);
        using var offClient = offCopy.CreateClient();
        using var onClient = onCopy.CreateClient();

        var probes = Enumerable.Range(0, 6).Select(static _ => Guid.NewGuid()).ToArray();
        foreach (var probe in probes)
        {
            await SendAsync(offCopy.Services, new CopySwitchProbeMessage(null, probe));
        }

        await onState.WaitForAsync(probes, WaitDeadline, Ct);
        Assert.Equal(0, offState.Calls);
    }

    private WebApplicationFactory<Program> CreateHost(CopySwitchProbeState state, bool consumesHere, int handBacks) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Queues:FallbackPollSeconds", "1");
            builder.UseSetting("Queues:CopySwitchHandBacks", handBacks.ToString(CultureInfo.InvariantCulture));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(state);
                services.AddSingleton<IQueuedMessageContributor, CopySwitchProbeContributor>();
                services.AddScoped<IQueuedMessageConsumer<CopySwitchProbeMessage>, CopySwitchProbeConsumer>();
                services.AddQueuedMessageCopySwitch<CopySwitchProbeMessage>(_ => consumesHere);
            });
        });

    private static async Task SendAsync(IServiceProvider services, CopySwitchProbeMessage message)
    {
        await using var scope = services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
        var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(message, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);
        Assert.True(result.IsSuccess);
    }

    private async Task WaitForReceivedAsync(long expected)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        while (started.Elapsed < WaitDeadline)
        {
            if (await CountReceivedAsync() >= expected)
            {
                return;
            }

            await Task.Delay(100, Ct);
        }

        Assert.Fail($"Llegaron {await CountReceivedAsync()} sobres '{Identity}' y se esperaban {expected}.");
    }

    // Wolverine guarda un rato cada sobre recibido (también los ya manejados): cuenta cuántos pasaron por esta base.
    private async Task<long> CountReceivedAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM messaging.wolverine_incoming_envelopes WHERE message_type = @type", connection);
        command.Parameters.AddWithValue("type", Identity);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    public sealed record CopySwitchProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed class CopySwitchProbeContributor : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages { get; } =
            [QueuedMessageDefinition.For<CopySwitchProbeMessage>(Identity, [], runsAsPlatform: true)];
    }

    public sealed class CopySwitchProbeConsumer(CopySwitchProbeState state) : IQueuedMessageConsumer<CopySwitchProbeMessage>
    {
        public Task<Result> ConsumeAsync(CopySwitchProbeMessage message, CancellationToken ct)
        {
            state.Record(message.ProbeId);
            return Task.FromResult(Result.Success());
        }
    }

    public sealed class CopySwitchProbeState
    {
        private readonly Lock _lock = new();
        private readonly HashSet<Guid> _seen = [];
        private int _calls;

        public int Calls => Volatile.Read(ref _calls);

        public void Record(Guid probeId)
        {
            Interlocked.Increment(ref _calls);
            lock (_lock)
            {
                _seen.Add(probeId);
            }
        }

        public async Task WaitForAsync(IReadOnlyCollection<Guid> probes, TimeSpan timeout, CancellationToken ct)
        {
            var started = System.Diagnostics.Stopwatch.StartNew();
            while (started.Elapsed < timeout)
            {
                lock (_lock)
                {
                    if (probes.All(_seen.Contains))
                    {
                        return;
                    }
                }

                await Task.Delay(50, ct);
            }

            Assert.Fail("La copia que consume no recibió todas las señales devueltas.");
        }
    }
}
