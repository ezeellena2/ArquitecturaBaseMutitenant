using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.TestFeatures.Tracing;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// KAN-690: un pedido que encola un mensaje se sigue hasta el trabajo de fondo que lo procesa. El consumidor corre en la
/// misma traza (<c>TraceId</c>) que el pedido, porque Wolverine guarda el contexto en el sobre y lo retoma al recibirlo.
/// </summary>
public sealed class RequestTraceToConsumerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_consumer_of_a_message_enqueued_by_a_request_runs_in_the_request_trace()
    {
        using var listener = new ActivityListener
        {
            ShouldListenTo = _ => true,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
        };
        ActivitySource.AddActivityListener(listener);
        var tracker = new TraceProbeTracker();
        await using var host = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(tracker);
            services.AddSingleton<IQueuedMessageContributor, TraceProbeContributor>();
            services.AddScoped<IQueuedMessageConsumer<TraceProbeMessage>, TraceProbeConsumer>();
        }));
        using var client = host.CreateClient();
        var traceId = ActivityTraceId.CreateRandom();
        var itemId = Guid.NewGuid();

        using var request = new HttpRequestMessage(HttpMethod.Post, $"/test/trace/{itemId}");
        request.Headers.Add("traceparent", $"00-{traceId}-{ActivitySpanId.CreateRandom()}-01");
        using var response = await client.SendAsync(request, Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");

        var consumed = await tracker.WaitForAsync(itemId).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Assert.Equal(traceId, consumed);

        // Control: encolado fuera de un pedido, el consumidor corre en otra traza; la del pedido viene del sobre.
        var unrelatedId = Guid.NewGuid();
        Activity.Current = null;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var sent = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async inner =>
            {
                await queue.SendAsync(new TraceProbeMessage(null, unrelatedId), inner);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(sent.IsSuccess);
        }

        var unrelated = await tracker.WaitForAsync(unrelatedId).WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Assert.NotNull(unrelated);
        Assert.NotEqual(traceId, unrelated);
    }
}
