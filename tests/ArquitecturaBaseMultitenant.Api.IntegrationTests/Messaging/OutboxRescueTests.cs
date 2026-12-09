using System.Collections.Concurrent;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.BackgroundJobs;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// B6 (KAN-401, ADR 0076 §5): comprueba que <see cref="OutboxRescueJob"/> despierte una fila vencida que quedó sin señal
/// cuando <c>Messaging:Outbox:DrainInBackground</c> está activo, que no haga nada con la bandera apagada, y que en reposo
/// ejecute una única consulta de lectura sin abrir transacción.
/// </summary>
public sealed class OutboxRescueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Due_row_without_signal_leaves_when_rescue_runs_and_disabled_flag_skips()
    {
        var isolatedChannel = $"rescue-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingSender(isolatedChannel);

        // 1. Inserta una fila ya vencida sin emitir ninguna señal de Wolverine.
        Guid messageId = Guid.Empty;
        await using (var silentHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.RemoveAll<IMessageQueue>();
                services.AddScoped<IMessageQueue, NoOpMessageQueue>();
            })))
        {
            using var _ = silentHost.CreateClient();
            await using var scope = silentHost.Services.CreateAsyncScope();
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var nowUtc = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var seeded = await unitOfWork.ExecuteInTransactionAsync(_ =>
            {
                messageId = outbox.Enqueue(isolatedChannel, "rescued-payload",
                    options: new Application.Models.Messaging.OutboxEnqueueOptions(DiscardAfterUtc: nowUtc.AddDays(1)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(seeded.IsSuccess);

            // Con DrainInBackground=false (el valor base de ApiFactory), el rescate no encola ni entrega nada.
            await ActivatorUtilities.CreateInstance<OutboxRescueJob>(silentHost.Services).RunAsync(Ct);
            var stillPending = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .SingleAsync(row => row.Id == messageId, Ct);
            Assert.Equal(OutboxStatus.Pending, stillPending.Status);
        }

        // 2. Con DrainInBackground=true, el rescate detecta la fila vencida, encola DrainOutbox y el drenaje la envía.
        await using var activeHost = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
            });
        });
        using var __ = activeHost.CreateClient();

        var delivered = sender.WaitForPayloadAsync("rescued-payload");
        await ActivatorUtilities.CreateInstance<OutboxRescueJob>(activeHost.Services).RunAsync(Ct);
        await delivered.WaitAsync(TimeSpan.FromSeconds(10), Ct);

        await using var verifyScope = activeHost.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var current = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == messageId, Ct);
            if (current.Status == OutboxStatus.Sent)
            {
                break;
            }

            await Task.Delay(25, Ct);
        }

        var saved = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == messageId, Ct);
        Assert.Equal(OutboxStatus.Sent, saved.Status);
    }

    [Fact]
    public async Task Idle_rescue_executes_a_single_read_query_without_opening_a_transaction()
    {
        var isolatedChannel = $"idle-rescue-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingSender(isolatedChannel);
        var counter = new AllCommandsAndTransactionsCounter();

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.AddDbContext<ApplicationDbContext>(options => options.AddInterceptors(counter));
            });
        });
        using var _ = host.CreateClient();

        await using var measuredScope = host.Services.CreateAsyncScope();
        counter.Target = measuredScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        counter.Reset();

        var job = new OutboxRescueJob(
            new FixedScopeFactory(measuredScope.ServiceProvider),
            Microsoft.Extensions.Options.Options.Create(new Application.Configuration.Messaging.OutboxOptions { DrainInBackground = true }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<OutboxRescueJob>.Instance);
        await job.RunAsync(Ct);

        Assert.Equal(1, counter.Commands);
        Assert.Equal(0, counter.Transactions);
    }

    private sealed class FixedScopeFactory(IServiceProvider provider) : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new NonDisposingScope(provider);

        private sealed class NonDisposingScope(IServiceProvider serviceProvider) : IServiceScope
        {
            public IServiceProvider ServiceProvider => serviceProvider;

            public void Dispose() { }
        }
    }

    private sealed class NoOpMessageQueue : IMessageQueue
    {
        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage =>
            Task.CompletedTask;

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage =>
            Task.CompletedTask;
    }

    private sealed class NotifyingSender(string key) : IChannelSender
    {
        private readonly ConcurrentDictionary<string, TaskCompletionSource> _waiters = new(StringComparer.Ordinal);

        public string Key => key;

        public Task WaitForPayloadAsync(string payload) =>
            _waiters.GetOrAdd(payload, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public Task SendAsync(string payload, CancellationToken cancellationToken)
        {
            _waiters.GetOrAdd(payload, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult();
            return Task.CompletedTask;
        }
    }

    private sealed class AllCommandsAndTransactionsCounter : DbCommandInterceptor, IDbTransactionInterceptor
    {
        private int _commands;
        private int _transactions;

        public DbContext? Target { get; set; }

        public int Commands => Volatile.Read(ref _commands);

        public int Transactions => Volatile.Read(ref _transactions);

        public void Reset()
        {
            Interlocked.Exchange(ref _commands, 0);
            Interlocked.Exchange(ref _transactions, 0);
        }

        private void TrackCommand(DbContext? context)
        {
            if (Target is not null && ReferenceEquals(context, Target))
            {
                Interlocked.Increment(ref _commands);
            }
        }

        private void TrackTransaction(DbContext? context)
        {
            if (Target is not null && ReferenceEquals(context, Target))
            {
                Interlocked.Increment(ref _transactions);
            }
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            TrackCommand(eventData.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            TrackCommand(eventData.Context);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            TrackCommand(eventData.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            TrackCommand(eventData.Context);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            TrackCommand(eventData.Context);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            TrackCommand(eventData.Context);
            return ValueTask.FromResult(result);
        }

        public InterceptionResult<DbTransaction> TransactionStarting(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result)
        {
            TrackTransaction(eventData.Context);
            return result;
        }

        public ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            TrackTransaction(eventData.Context);
            return ValueTask.FromResult(result);
        }
    }
}
