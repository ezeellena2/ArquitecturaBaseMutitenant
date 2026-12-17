using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Auth;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>La copia apagada posterga una señal real de la cola compartida sin gastar el presupuesto de intentos.</summary>
public sealed class QueuedMessageCopySwitchTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task A_message_taken_by_a_copy_that_does_not_consume_it_reaches_the_copy_that_does()
    {
        var ct = TestContext.Current.CancellationToken;
        var off = new TraceProbeTracker();
        var on = new TraceProbeTracker();
        await using var db = NpgsqlDataSource.Create(factory.AdminConnectionString);
        await using var state = db.CreateCommand("""
            SELECT f.status || ':' || f.attempts FROM dispatch.dispatch_events e
            JOIN dispatch.dispatch_effects f USING(origin,effect_key,revision)
            WHERE e.contract='identity.notify-account-recovery'
            """);

        await using (var producer = CreateHost(off, consumesHere: false))
        {
            await using var scope = producer.Services.CreateAsyncScope();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var result = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async token =>
            {
                await queue.SendAsync(new NotifyAccountRecovery(), token);
                return Result.Success();
            }, CommitPolicy.OnSuccess, ct);
            Assert.True(result.IsSuccess);
            await WaitForStateAsync("ready:0");
            Assert.False(off.HasDelivery);
        }

        await using var receiver = CreateHost(on, consumesHere: true);
        using var client = receiver.CreateClient();
        await on.NextAsync(ct);
        await WaitForStateAsync("done:1");
        Assert.False(off.HasDelivery);
        Assert.False(on.HasDelivery);

        async Task WaitForStateAsync(string expected)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            while ((string?)await state.ExecuteScalarAsync(timeout.Token) != expected)
                await Task.Delay(100, timeout.Token);
        }
    }

    private WebApplicationFactory<Program> CreateHost(TraceProbeTracker tracker, bool consumesHere) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Queues:KeyRingRetrySeconds", "1");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(tracker);
                services.RemoveAll<IQueuedMessageConsumer<NotifyAccountRecovery>>();
                services.AddScoped<IQueuedMessageConsumer<NotifyAccountRecovery>, TraceProbeConsumer>();
                services.AddQueuedMessageCopySwitch<NotifyAccountRecovery>(_ => consumesHere);
            });
        });
}
