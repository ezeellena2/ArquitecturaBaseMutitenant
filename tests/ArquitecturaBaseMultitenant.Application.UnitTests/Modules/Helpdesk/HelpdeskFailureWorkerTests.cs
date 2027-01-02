using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>El host puede pedir el cierre después de liberar el trabajador o mientras termina una captura.</summary>
public sealed class HelpdeskFailureWorkerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Stop_after_disposal_is_safe_with_or_without_a_pending_read(bool listening)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        using var worker = Worker(services, new HelpdeskFailureQueue(), listening);
        await worker.StartAsync(Ct);

        worker.Dispose();
        await worker.StopAsync(Ct);
        await worker.StopAsync(Ct);
    }

    [Fact]
    public async Task Both_stops_join_the_consumer_even_when_disposal_overlaps_shutdown()
    {
        var consumer = new PausedConsumer();
        await using var services = new ServiceCollection().AddSingleton<IHelpdeskFailureService>(consumer).BuildServiceProvider();
        var queue = new HelpdeskFailureQueue();
        using var worker = Worker(services, queue, true);
        await worker.StartAsync(Ct);
        queue.Write(new(new(null, "fixture"), DateTime.UnixEpoch, "source", 12, null, null));
        await consumer.Entered.Task.WaitAsync(Ct);

        var first = worker.StopAsync(Ct);
        worker.Dispose();
        var second = worker.StopAsync(Ct);
        try
        {
            Assert.False(first.IsCompleted);
            Assert.False(second.IsCompleted);
        }
        finally
        {
            consumer.Release.TrySetResult();
            await Task.WhenAll(first, second);
        }
        Assert.True(consumer.Canceled);
    }

    [Fact]
    public async Task Discarded_failures_leave_one_warning_with_their_count()
    {
        var collector = new FakeLogCollector();
        using var logs = LoggerFactory.Create(builder => builder.AddProvider(new FakeLoggerProvider(collector)));
        var consumer = new PausedConsumer();
        consumer.Release.TrySetResult();
        await using var services = new ServiceCollection().AddSingleton<IHelpdeskFailureService>(consumer).BuildServiceProvider();
        var queue = new HelpdeskFailureQueue();
        for (var i = 0; i < HelpdeskFailureQueue.Capacity + 3; i++)
            queue.Write(new(new(null, "fixture"), DateTime.UnixEpoch, "source", 12, null, null));
        using var worker = Worker(services, queue, true, logs);
        await worker.StartAsync(Ct);
        while (collector.Count == 0) await Task.Delay(10, Ct);
        await worker.StopAsync(Ct);

        var record = Assert.Single(collector.GetSnapshot());
        Assert.Equal(LogLevel.Warning, record.Level);
        Assert.Contains("3", record.Message, StringComparison.Ordinal);
    }

    private static HelpdeskFailureWorker Worker(ServiceProvider services, HelpdeskFailureQueue queue, bool listening,
        ILoggerFactory? logs = null)
    {
        var runner = new TenantJobRunner(services.GetRequiredService<IServiceScopeFactory>(), NullLogger<TenantJobRunner>.Instance);
        return new(new HelpdeskAvailability(true, false), new HelpdeskFailurePump(queue, runner), queue,
            logs ?? NullLoggerFactory.Instance, new FakeTimeProvider(), listening ? new HelpdeskFailureSources([], () => null, []) : null);
    }

    private sealed class PausedConsumer : IHelpdeskFailureService
    {
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Canceled { get; private set; }

        public async Task<Result<HelpdeskFailureAction>> ConsumeAsync(HelpdeskFailure failure, CancellationToken ct)
        {
            Entered.TrySetResult();
            await Release.Task;
            Canceled = ct.IsCancellationRequested;
            return HelpdeskFailureAction.Count;
        }
    }
}
