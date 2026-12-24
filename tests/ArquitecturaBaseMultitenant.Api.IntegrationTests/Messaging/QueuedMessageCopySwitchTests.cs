using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using RabbitMQ.Client;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

public sealed class QueuedMessageCopySwitchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Flow = "whatsapp.resend-lost-flow-reply";
    private const string Waiting = "whatsapp.check-waiting-notices";

    [Fact]
    public async Task A_message_taken_by_a_copy_that_does_not_consume_it_reaches_the_copy_that_does()
    {
        var ct = TestContext.Current.CancellationToken;
        var off = new Probe();
        var on = new Probe();
        await using var producer = CreateHost(off, false);
        using var web = producer.CreateClient();
        var settings = RabbitMqDispatchSettings.Read(producer.Services.GetRequiredService<IConfiguration>(),
            producer.Services.GetRequiredService<DatabaseConnections>());
        await using var connection = await settings.Broker.CreateConnectionAsync(ct);
        await using var channel = await connection.CreateChannelAsync(new CreateChannelOptions(true, true), ct);
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);

        // Sin ninguna copia apta, el trabajo queda en Rabbit y la recuperación de cuenta sigue operativa.
        await SendAsync();
        await off.Identity.NextAsync(ct);
        Assert.Equal(0, off.Messages);
        Assert.Equal(0u, await channel.ConsumerCountAsync("dispatch.files", ct));
        await UntilAsync(async token => await channel.MessageCountAsync("dispatch.work." + Flow, token) == 1
            && await channel.MessageCountAsync("dispatch.work." + Waiting, token) == 1);
        Assert.Equal(0L, await CountAsync("true", ct));

        // La primera copia sigue conectada. La segunda recibe también lo que ya estaba en espera.
        await using var receiver = CreateHost(on, true);
        using var worker = receiver.CreateClient();
        await UntilAsync(async token => await CountAsync("f.status='done' AND f.attempts=1", token) == 2);
        // La copia toma lo que esperaba en las rutas propias antes de terminar de suscribirse a «work» y a los archivos.
        await UntilAsync(async token => await channel.ConsumerCountAsync("dispatch.files", token) == 1
            && await channel.ConsumerCountAsync("dispatch.work", token) == 2);

        // Repetir los mismos punteros y además generar trabajo nuevo mientras ambas escuchan.
        await using (var command = db.CreateCommand("""
            SELECT event_id,lineage_id,contract FROM dispatch.dispatch_events JOIN dispatch.dispatch_owner USING(origin)
            WHERE contract IN ('whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices')
            """))
        await using (var rows = await command.ExecuteReaderAsync(ct))
        {
            while (await rows.ReadAsync(ct))
                await new DispatchWire(rows.GetGuid(0), rows.GetGuid(1), rows.GetString(2), "work").PublishAsync(channel, null, ct);
        }
        await SendAsync();
        await UntilAsync(async token => await CountAsync("f.status='done' AND f.attempts=1 AND f.not_before IS NULL", token) == 4);
        Assert.Equal(0, off.Messages);
        Assert.Equal(2, on.Flows);
        Assert.Equal(2, on.Notices);
        Assert.Equal(0u, await channel.MessageCountAsync("failed.work", ct));

        async Task SendAsync()
        {
            await using var scope = producer.Services.CreateAsyncScope();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await queue.SendAsync(new ResendLostFlowReply(Guid.NewGuid(), Guid.NewGuid()), token);
                await queue.SendAsync(new CheckWhatsAppWaitingNotices(), token);
                await queue.SendAsync(new NotifyAccountRecovery(), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(result.IsSuccess);
        }

        async Task<long> CountAsync(string condition, CancellationToken token)
        {
            await using var state = db.CreateCommand($"""
                SELECT count(*) FROM dispatch.dispatch_events e JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
                WHERE e.contract IN ('whatsapp.resend-lost-flow-reply','whatsapp.check-waiting-notices') AND {condition}
                """);
            return (long)(await state.ExecuteScalarAsync(token))!;
        }

        async Task UntilAsync(Func<CancellationToken, Task<bool>> ready)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            while (!await ready(timeout.Token)) await Task.Delay(50, timeout.Token);
        }
    }

    private WebApplicationFactory<Program> CreateHost(Probe probe, bool enabled) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", enabled.ToString());
            builder.UseSetting("Queues:FileWorkerEnabled", enabled.ToString());
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(probe.Identity);
                services.RemoveAll<IQueuedMessageConsumer<NotifyAccountRecovery>>();
                services.AddScoped<IQueuedMessageConsumer<NotifyAccountRecovery>, TraceProbeConsumer>();
                services.RemoveAll<IQueuedMessageConsumer<ResendLostFlowReply>>();
                services.RemoveAll<IQueuedMessageConsumer<CheckWhatsAppWaitingNotices>>();
                services.AddSingleton<IQueuedMessageConsumer<ResendLostFlowReply>>(probe);
                services.AddSingleton<IQueuedMessageConsumer<CheckWhatsAppWaitingNotices>>(probe);
            });
        });

    private sealed class Probe : IQueuedMessageConsumer<ResendLostFlowReply>, IQueuedMessageConsumer<CheckWhatsAppWaitingNotices>
    {
        public TraceProbeTracker Identity { get; } = new();
        private int _flows;
        private int _notices;
        public int Flows => Volatile.Read(ref _flows);
        public int Notices => Volatile.Read(ref _notices);
        public int Messages => Flows + Notices;

        public Task<Result> ConsumeAsync(ResendLostFlowReply message, CancellationToken ct)
        {
            Interlocked.Increment(ref _flows);
            return Task.FromResult(Result.Success());
        }

        public Task<Result> ConsumeAsync(CheckWhatsAppWaitingNotices message, CancellationToken ct)
        {
            Interlocked.Increment(ref _notices);
            return Task.FromResult(Result.Success());
        }
    }
}
