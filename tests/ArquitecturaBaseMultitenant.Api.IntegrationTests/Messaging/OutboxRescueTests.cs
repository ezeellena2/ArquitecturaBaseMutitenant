using System.Collections.Concurrent;
using System.Data.Common;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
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
/// B6 y B3 (KAN-401, KAN-472, ADR 0076 §5): comprueba que la red de seguridad y el bootstrap de arranque despierten una fila
/// vencida que quedó sin señal cuando <c>Messaging:Outbox:DrainInBackground</c> está activo, que no hagan nada con la bandera
/// apagada, que en reposo ejecuten una única consulta de lectura sin abrir transacción, y que <c>OutboxDrain</c> agende un
/// reintento diferido cuando falta el anillo de claves y entregue al quedar listo.
/// </summary>
public sealed class OutboxRescueTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Due_row_without_signal_leaves_when_rescue_runs_and_disabled_flag_skips()
    {
        var isolatedChannel = $"rescue-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingSender(isolatedChannel);

        // 1. Inserta una fila ya vencida sin emitir ninguna señal de RabbitMQ.
        Guid messageId = Guid.Empty;
        var signals = new NoOpMessageQueue();
        await using (var silentHost = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.RemoveAll<IMessageQueue>();
                services.AddSingleton<IMessageQueue>(signals);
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
            var signalsAfterSeed = signals.Count;

            // Con DrainInBackground=false (el valor base de ApiFactory), la red de seguridad no encola ni entrega nada.
            var rescue = ActivatorUtilities.CreateInstance<OutboxSafetyNetParticipant>(silentHost.Services);
            await rescue.RunAsync(startedAtUtc: null, Ct);
            Assert.Equal(signalsAfterSeed, signals.Count);
            // Si esta copia gana el turno de arranque, despierta a la que sí puede consumir.
            await rescue.RunAsync(nowUtc, Ct);
            Assert.Equal(signalsAfterSeed + 1, signals.Count);
            var stillPending = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .SingleAsync(row => row.Id == messageId, Ct);
            Assert.Equal(OutboxStatus.Pending, stillPending.Status);
        }

        // 2. Una copia con drenaje activo puede completar la entrega.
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
        await activeHost.Services.GetRequiredService<BackgroundWakeupBootstrap>().StartAsync(Ct);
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

        var participant = new OutboxSafetyNetParticipant(
            new FixedScopeFactory(measuredScope.ServiceProvider),
            Microsoft.Extensions.Options.Options.Create(new Application.Configuration.Messaging.OutboxOptions { DrainInBackground = true }),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<OutboxSafetyNetParticipant>.Instance);
        await participant.RunAsync(startedAtUtc: null, Ct);

        Assert.Equal(1, counter.Commands);
        Assert.Equal(0, counter.Transactions);
    }

    [Fact]
    public async Task Outbox_drain_schedules_deferred_retry_when_key_ring_is_not_ready_and_delivers_once_ready()
    {
        var isolatedChannel = $"kr-retry-{Guid.NewGuid():N}"[..24];
        var sender = new NotifyingSender(isolatedChannel);
        var keyRing = new ToggleableKeyRingReadiness(initiallyReady: false);

        await using var host = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Messaging:Outbox:DrainInBackground", "true");
            builder.UseSetting("Queues:KeyRingRetrySeconds", "1");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => sender);
                services.AddSingleton<IKeyRingReadiness>(keyRing);
            });
        });
        using var _ = host.CreateClient();

        Guid messageId = Guid.Empty;
        await using (var seedScope = host.Services.CreateAsyncScope())
        {
            // Encola sin emitir señal inicial para aislar el reintento propio de OutboxDrain cuando el anillo aún no está listo.
            var db = seedScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var protector = seedScope.ServiceProvider.GetRequiredService<IPayloadProtector>();
            var nowUtc = seedScope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;
            var uow = seedScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var seeded = await uow.ExecuteInTransactionAsync(_ =>
            {
                var row = OutboxMessage.Enqueue(
                    isolatedChannel,
                    protector.Protect("keyring-recovered-payload"),
                    nowUtc,
                    discardAfterUtc: nowUtc.AddHours(1));
                messageId = row.Id;
                db.OutboxMessages.Add(row);
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(seeded.IsSuccess);
        }

        // 1. Con el anillo apagado, OutboxDrain no reclama la fila pero agenda una señal diferida en RabbitMQ.
        var drain = host.Services.GetRequiredService<IOutboxDrain>();
        await drain.DrainAsync(Ct);

        await using (var checkScope = host.Services.CreateAsyncScope())
        {
            var pending = await checkScope.ServiceProvider.GetRequiredService<ApplicationDbContext>().OutboxMessages.AsNoTracking()
                .SingleAsync(row => row.Id == messageId, Ct);
            Assert.Equal(OutboxStatus.Pending, pending.Status);
        }

        // 2. Al habilitarse el anillo, la señal diferida despierta sola a OutboxDrain y entrega el mensaje sin cron por minuto.
        var delivered = sender.WaitForPayloadAsync("keyring-recovered-payload");
        keyRing.SetReady(true);
        await delivered.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        await using var verifyScope = host.Services.CreateAsyncScope();
        var verifyDb = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var current = await verifyDb.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == messageId, Ct);
            if (current.Status == OutboxStatus.Sent)
            {
                break;
            }

            await Task.Delay(25, Ct);
        }

        var finalRow = await verifyDb.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == messageId, Ct);
        Assert.Equal(OutboxStatus.Sent, finalRow.Status);
    }

    private sealed class ToggleableKeyRingReadiness(bool initiallyReady) : IKeyRingReadiness
    {
        private int _ready = initiallyReady ? 1 : 0;


        public void SetReady(bool ready) => Volatile.Write(ref _ready, ready ? 1 : 0);

        public Task<bool> MatchesAsync(CancellationToken ct) =>
            Task.FromResult(Volatile.Read(ref _ready) == 1);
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
        public int Count { get; private set; }

        public Task SendAsync<TMessage>(TMessage message, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage =>
            SendAsync(message, TimeSpan.Zero, cancellationToken);

        public Task SendAsync<TMessage>(TMessage message, TimeSpan delay, CancellationToken cancellationToken)
            where TMessage : class, IQueuedMessage
        {
            Count++;
            return Task.CompletedTask;
        }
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
