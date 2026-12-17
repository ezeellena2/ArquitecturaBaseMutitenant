using System.Collections.Concurrent;
using System.Diagnostics;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Wolverine;
using Wolverine.Attributes;
using Wolverine.Postgresql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// ADR 0076 §3 (B6, KAN-439): comprueba que <see cref="IMessageQueue"/> exija una transacción activa de
/// <see cref="IUnitOfWork"/>, persista el sobre en la misma transacción, despache por <c>LISTEN/NOTIFY</c> en menos de
/// 2 s tras el commit con token propio (lejos del sondeo de respaldo de 30 s), descarte con el rollback tanto la fila
/// como cualquier pendiente en memoria ante otra transacción en el mismo scope, y recupere por el agente de durabilidad
/// un sobre confirmado cuyo despacho posterior al commit no llegó a correr.
/// </summary>
public sealed class MessageQueueOutboxTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly TimeSpan FastDeliveryDeadline = TimeSpan.FromSeconds(2);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Outside_unit_of_work_send_throws_and_persists_nothing()
    {
        var tracker = new OutboxProbeTracker();
        await using var host = CreateProbeHost(tracker);

        await using var scope = host.Services.CreateAsyncScope();
        var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
        var immediateId = Guid.NewGuid();
        var delayedId = Guid.NewGuid();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queue.SendAsync(new OutboxProbeMessage(null, immediateId), Ct));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            queue.SendAsync(new OutboxProbeMessage(null, delayedId), TimeSpan.FromSeconds(5), Ct));

        Assert.Equal(0, await CountPersistedEnvelopesAsync());
        Assert.False(tracker.WasReceived(immediateId));
        Assert.False(tracker.WasReceived(delayedId));
    }

    [Fact]
    public async Task Commit_delivers_via_listen_notify_under_two_seconds_and_supports_scheduled_delay()
    {
        var tracker = new OutboxProbeTracker();
        await using var host = CreateProbeHost(tracker, fallbackPollSeconds: 30, scheduledPollSeconds: 1);

        // Calienta la suscripción LISTEN y la compilación dinámica Roslyn del primer sobre antes de medir latencia (< 2 s vs 30 s de sondeo).
        var warmupId = Guid.NewGuid();
        var warmupWaiter = tracker.WaitForAsync(warmupId);
        await using (var warmupScope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = warmupScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = warmupScope.ServiceProvider.GetRequiredService<IMessageQueue>();
            _ = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, warmupId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
        }

        await warmupWaiter.WaitAsync(TimeSpan.FromSeconds(15), Ct);

        var immediateId = Guid.NewGuid();
        var waiter = tracker.WaitForAsync(immediateId);
        Stopwatch stopwatch;

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();

            stopwatch = Stopwatch.StartNew();
            var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, immediateId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);

            Assert.True(result.IsSuccess);
        }

        await waiter.WaitAsync(FastDeliveryDeadline, Ct);
        stopwatch.Stop();
        Assert.True(
            stopwatch.Elapsed < FastDeliveryDeadline,
            $"El mensaje tardó {stopwatch.Elapsed.TotalMilliseconds:F0} ms; debía despertar por LISTEN/NOTIFY (< 2000 ms) sin esperar el sondeo de 30 s.");

        // Aunque el token del pedido se cancele justo después del commit (antes del despacho en IAfterCommit),
        // WolverineMessageQueue despacha con su propio token con plazo y despierta igual por LISTEN/NOTIFY (< 2 s).
        var cancelledRequestMsgId = Guid.NewGuid();
        var cancelledRequestWaiter = tracker.WaitForAsync(cancelledRequestMsgId);
        using (var requestCts = CancellationTokenSource.CreateLinkedTokenSource(Ct))
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var afterCommit = scope.ServiceProvider.GetRequiredService<IAfterCommit>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();

            var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                // Se registra primero para cancelar el token del pedido antes de que corra el flush del outbox.
                afterCommit.Add(() => requestCts.Cancel());
                await queue.SendAsync(new OutboxProbeMessage(null, cancelledRequestMsgId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, requestCts.Token);

            Assert.True(result.IsSuccess);
        }

        await cancelledRequestWaiter.WaitAsync(FastDeliveryDeadline, Ct);

        var delayedId = Guid.NewGuid();
        var delayedWaiter = tracker.WaitForAsync(delayedId);
        var delayStopwatch = Stopwatch.StartNew();

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();

            var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, delayedId), TimeSpan.FromMilliseconds(500), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);

            Assert.True(result.IsSuccess);
        }

        await delayedWaiter.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        delayStopwatch.Stop();
        Assert.True(delayStopwatch.Elapsed >= TimeSpan.FromMilliseconds(350));
    }

    [Fact]
    public async Task Rollback_discards_row_and_subsequent_commit_in_same_scope_delivers_only_second_message()
    {
        var tracker = new OutboxProbeTracker();
        await using var host = CreateProbeHost(tracker);

        var rolledBackFailureId = Guid.NewGuid();
        var rolledBackExceptionId = Guid.NewGuid();
        var committedSecondId = Guid.NewGuid();
        var secondWaiter = tracker.WaitForAsync(committedSecondId);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();

            // 1. Rollback por Result fallido con CommitPolicy.OnSuccess.
            var failed = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, rolledBackFailureId), ct);
                return Result.Failure(Error.Conflict("Test.Rollback", "Rollback."));
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(failed.IsFailure);

            // 2. Rollback por excepción en el mismo scope.
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync<Result>(async ct =>
                {
                    await queue.SendAsync(new OutboxProbeMessage(null, rolledBackExceptionId), ct);
                    throw new InvalidOperationException("Simulated boom inside UnitOfWork.");
                }, CommitPolicy.OnSuccess, Ct));

            Assert.Equal(0, await CountPersistedEnvelopesAsync());

            // 3. Commit posterior en el MISMO scope: solo debe salir committedSecondId.
            var committed = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, committedSecondId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(committed.IsSuccess);
        }

        await secondWaiter.WaitAsync(FastDeliveryDeadline, Ct);
        await Task.Delay(250, Ct);

        Assert.False(tracker.WasReceived(rolledBackFailureId));
        Assert.False(tracker.WasReceived(rolledBackExceptionId));
        Assert.True(tracker.WasReceived(committedSecondId));
    }

    [Fact]
    public async Task Unflushed_committed_outbox_row_is_recovered_by_durability_agent_after_stale_time()
    {
        var tracker = new OutboxProbeTracker();
        await using var host = CreateProbeHost(
            tracker,
            fallbackPollSeconds: 30,
            scheduledPollSeconds: 1,
            outboxStaleSeconds: 1,
            sweepSeconds: 5,
            fastRecoveryTimers: true);

        var recoveredId = Guid.NewGuid();
        var waiter = tracker.WaitForAsync(recoveredId);

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
            var wolverineQueue = scope.ServiceProvider.GetRequiredService<WolverineMessageQueue>();
            wolverineQueue.SuppressPostCommitFlushForTesting = true;

            var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new OutboxProbeMessage(null, recoveredId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);

            Assert.True(result.IsSuccess);
        }

        // La fila quedó confirmada en messaging.wolverine_outgoing_envelopes sin despacho posterior al commit (caída simulada);
        // el agente de durabilidad la recupera tras OutboxStaleTime (1 s en este test).
        await waiter.WaitAsync(TimeSpan.FromSeconds(15), Ct);
        Assert.True(tracker.WasReceived(recoveredId));
    }

    [Fact]
    public async Task Runs_as_platform_message_enqueues_from_organization_platform_and_unscoped_and_throws_when_tenant_id_is_set()
    {
        var tracker = new OutboxProbeTracker();
        await using var host = CreateProbeHost(tracker, scheduledPollSeconds: 1);
        await using var platformHost = CreateProbeHost(tracker, scheduledPollSeconds: 1, simulatedAccess: Access.Platform);

        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        var fromOrgId = Guid.NewGuid();
        var fromPlatformId = Guid.NewGuid();
        var fromUnscopedId = Guid.NewGuid();
        var fromOrgDelayedId = Guid.NewGuid();

        var waitFromOrg = tracker.WaitForAsync(fromOrgId);
        var waitFromPlatform = tracker.WaitForAsync(fromPlatformId);
        var waitFromUnscoped = tracker.WaitForAsync(fromUnscopedId);
        var waitFromOrgDelayed = tracker.WaitForAsync(fromOrgDelayedId);

        // 1. Desde una organización activa: con TenantId nulo se encola (inmediato y agendado), pero con TenantId (propio o ajeno) lanza.
        await using (var orgScope = host.Services.CreateAsyncScope())
        {
            using var entered = orgScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantA);
            var unitOfWork = orgScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = orgScope.ServiceProvider.GetRequiredService<IMessageQueue>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await queue.SendAsync(new PlatformSignalProbeMessage(tenantA, Guid.NewGuid()), ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await queue.SendAsync(new PlatformSignalProbeMessage(tenantB, Guid.NewGuid()), TimeSpan.FromSeconds(5), ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));

            var sent = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new PlatformSignalProbeMessage(null, fromOrgId), ct);
                await queue.SendAsync(new PlatformSignalProbeMessage(null, fromOrgDelayedId), TimeSpan.FromMilliseconds(150), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(sent.IsSuccess);
        }

        // 2. Desde un operador de Plataforma: con TenantId nulo se encola; con TenantId no nulo lanza.
        await using (var platformScope = platformHost.Services.CreateAsyncScope())
        {
            var unitOfWork = platformScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = platformScope.ServiceProvider.GetRequiredService<IMessageQueue>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await queue.SendAsync(new PlatformSignalProbeMessage(tenantA, Guid.NewGuid()), ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));

            var sent = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new PlatformSignalProbeMessage(null, fromPlatformId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(sent.IsSuccess);
        }

        // 3. Sin alcance ni usuario (pedido anónimo o ingesta de sistema): con TenantId nulo se encola; con TenantId no nulo lanza.
        await using (var unscoped = host.Services.CreateAsyncScope())
        {
            var unitOfWork = unscoped.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var queue = unscoped.ServiceProvider.GetRequiredService<IMessageQueue>();

            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                unitOfWork.ExecuteInTransactionAsync(async ct =>
                {
                    await queue.SendAsync(new PlatformSignalProbeMessage(tenantA, Guid.NewGuid()), ct);
                    return Result.Success();
                }, CommitPolicy.OnSuccess, Ct));

            var sent = await unitOfWork.ExecuteInTransactionAsync(async ct =>
            {
                await queue.SendAsync(new PlatformSignalProbeMessage(null, fromUnscopedId), ct);
                return Result.Success();
            }, CommitPolicy.OnSuccess, Ct);
            Assert.True(sent.IsSuccess);
        }

        await Task.WhenAll(
            waitFromOrg.WaitAsync(FastDeliveryDeadline, Ct),
            waitFromPlatform.WaitAsync(FastDeliveryDeadline, Ct),
            waitFromUnscoped.WaitAsync(FastDeliveryDeadline, Ct),
            waitFromOrgDelayed.WaitAsync(TimeSpan.FromSeconds(10), Ct));
    }

    private WebApplicationFactory<Program> CreateProbeHost(
        OutboxProbeTracker tracker,
        int fallbackPollSeconds = 30,
        int scheduledPollSeconds = 5,
        int outboxStaleSeconds = 60,
        int sweepSeconds = 30,
        bool fastRecoveryTimers = false,
        Access? simulatedAccess = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Queues:FallbackPollSeconds", fallbackPollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:ScheduledPollSeconds", scheduledPollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:OutboxStaleSeconds", outboxStaleSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:OrphanedSweepSeconds", sweepSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:HealthCheckPollSeconds", sweepSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(tracker);
                services.AddSingleton<IQueuedMessageContributor, PlatformSignalProbeContributor>();
                services.AddScoped<IQueuedMessageConsumer<PlatformSignalProbeMessage>, PlatformSignalProbeConsumer>();
                if (simulatedAccess is { } access)
                {
                    services.AddScoped<ICurrentUser>(_ => new SimulatedCurrentUser(access));
                }

                services.ConfigureWolverine(opts =>
                {
                    if (fastRecoveryTimers)
                    {
                        opts.Durability.ScheduledJobFirstExecution = TimeSpan.FromMilliseconds(200);
                        opts.Durability.ScheduledJobPollingTime = TimeSpan.FromMilliseconds(400);
                        opts.Durability.OrphanedMessageSweepPollingTime = TimeSpan.FromMilliseconds(400);
                    }

                    opts.RegisterMessageType(typeof(OutboxProbeMessage), "probe.outbox-delivery");
                    opts.PublishMessage<OutboxProbeMessage>().ToPostgresqlQueue(QueuesRegistration.WorkQueueName);
                    opts.Discovery.IncludeType<OutboxProbeHandler>();
                });
            });
        });

    private async Task<long> CountPersistedEnvelopesAsync()
    {
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("""
            SELECT (SELECT count(*) FROM messaging.wolverine_outgoing_envelopes)
                 + (SELECT count(*) FROM messaging.wolverine_queue_work)
                 + (SELECT count(*) FROM messaging.wolverine_queue_work_scheduled)
            """, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }

    public sealed record OutboxProbeMessage(Guid? TenantId, Guid ItemId) : IQueuedMessage;

    public sealed record PlatformSignalProbeMessage(Guid? TenantId, Guid ItemId) : IQueuedMessage;

    public sealed class PlatformSignalProbeContributor : IQueuedMessageContributor
    {
        public IEnumerable<QueuedMessageDefinition> Messages
        {
            get
            {
                yield return QueuedMessageDefinition.For<PlatformSignalProbeMessage>(
                    "probe.platform-signal",
                    [TimeSpan.FromSeconds(5)],
                    runsAsPlatform: true);
            }
        }
    }

    public sealed class PlatformSignalProbeConsumer(OutboxProbeTracker tracker) : IQueuedMessageConsumer<PlatformSignalProbeMessage>
    {
        public Task<Result> ConsumeAsync(PlatformSignalProbeMessage message, CancellationToken ct)
        {
            tracker.Record(message.ItemId);
            return Task.FromResult(Result.Success());
        }
    }

    private sealed class SimulatedCurrentUser(Access access) : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public Access? Access { get; } = access;
    }

    [WolverineHandler]
    public sealed class OutboxProbeHandler
    {
        public static Task HandleAsync(OutboxProbeMessage message, OutboxProbeTracker tracker)
        {
            tracker.Record(message.ItemId);
            return Task.CompletedTask;
        }
    }

    public sealed class OutboxProbeTracker
    {
        private readonly ConcurrentDictionary<Guid, int> _counts = new();
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _waiters = new();

        public void Record(Guid itemId)
        {
            _counts.AddOrUpdate(itemId, 1, static (_, current) => current + 1);
            if (_waiters.TryGetValue(itemId, out var waiter))
            {
                waiter.TrySetResult();
            }
        }

        public bool WasReceived(Guid itemId) => _counts.ContainsKey(itemId);

        public Task WaitForAsync(Guid itemId) =>
            _waiters.GetOrAdd(itemId, static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
    }
}
