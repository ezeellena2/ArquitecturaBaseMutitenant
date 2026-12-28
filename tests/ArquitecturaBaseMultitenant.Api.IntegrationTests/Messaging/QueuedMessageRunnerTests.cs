using System.Collections.Concurrent;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Queues;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>Prueba el ejecutor de RabbitMQ con los ámbitos y las políticas reales de PostgreSQL.
/// Las reservas, los reintentos y el vencimiento de contratos desconocidos se verifican en DispatchReceiverTests.</summary>
public sealed class QueuedMessageRunnerTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int LongRetryCount = 27;
    private static readonly TimeSpan WaitDeadline = TimeSpan.FromSeconds(15);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Tenant_message_sees_only_its_organization_under_rls_and_null_tenant_runs_as_platform()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var widgetA = await InsertWidgetAsync(tenantA, "widget-a");
        _ = await InsertWidgetAsync(tenantB, "widget-b");

        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state);

        var orgCaseId = Guid.NewGuid();
        var platformCaseId = Guid.NewGuid();
        var orgWaiter = state.WaitRlsAsync(orgCaseId);
        var platformWaiter = state.WaitRlsAsync(platformCaseId);

        await ExecuteAsync(host.Services, new RlsProbeMessage(tenantA, orgCaseId));
        await ExecuteAsync(host.Services, new RlsProbeMessage(null, platformCaseId));

        var orgObservation = await orgWaiter.WaitAsync(WaitDeadline, Ct);
        var platformObservation = await platformWaiter.WaitAsync(WaitDeadline, Ct);

        Assert.Equal(tenantA, orgObservation.BoundTenantId);
        Assert.Equal([widgetA], orgObservation.VisibleWidgetIds);

        Assert.Null(platformObservation.BoundTenantId);
        Assert.Empty(platformObservation.VisibleWidgetIds);
    }

    [Fact]
    public async Task Unready_key_ring_reschedules_without_burning_attempts_and_executes_when_ring_matches()
    {
        var keyRing = new SwitchableKeyRing(initial: false);
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state, extraKeyRing: keyRing);
        var message = new KeyRingProbeMessage(null, Guid.NewGuid());
        var runner = host.Services.GetRequiredService<QueuedMessageRunner>();
        var definition = host.Services.GetRequiredService<QueuedMessageCatalog>().GetRequired(message.GetType());
        Assert.False(await runner.CanDispatchAsync(definition, Ct));
        Assert.Equal(0, state.KeyRingConsumeCalls(message.ProbeId));
        keyRing.SetMatches(true);
        Assert.True(await runner.CanDispatchAsync(definition, Ct));
        Assert.NotNull(await runner.RunAttemptAsync(message, definition, 1, Ct));
        Assert.Null(await runner.RunAttemptAsync(message, definition, 2, Ct));
        Assert.Equal(2, state.KeyRingConsumeCalls(message.ProbeId));
    }

    [Fact]
    public async Task A_message_for_another_organization_is_refused_from_an_organization_and_from_platform()
    {
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state);
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();

        // Desde la organización A, un mensaje para B o para Plataforma (null) se rechaza tanto inmediato como con espera.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            using var entered = scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantA);
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendInTransactionAsync(
                scope.ServiceProvider, new RlsProbeMessage(tenantB, Guid.NewGuid())));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendDelayedInTransactionAsync(
                scope.ServiceProvider, new RlsProbeMessage(tenantB, Guid.NewGuid()), TimeSpan.FromMinutes(5)));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendInTransactionAsync(
                scope.ServiceProvider, new RlsProbeMessage(null, Guid.NewGuid())));
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendInTransactionAsync(
                scope.ServiceProvider, new SystemRoutedProbeMessage(tenantB, Guid.NewGuid())));
        }

        // Sin ITenantScope.Enter, un mensaje común con organización también se rechaza.
        await using (var scope = host.Services.CreateAsyncScope())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendInTransactionAsync(
                scope.ServiceProvider, new RlsProbeMessage(tenantB, Guid.NewGuid())));
        }

        // Un operador de Plataforma sin ITenantScope.Enter (y sin su SecurityEvent) tampoco puede usar AllowsSystemRouting.
        await using (var operatorHost = CreateRunnerHost(state, simulatedAccess: ArquitecturaBaseMultitenant.Domain.Users.Access.Platform))
        await using (var scope = operatorHost.Services.CreateAsyncScope())
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => SendInTransactionAsync(
                scope.ServiceProvider, new SystemRoutedProbeMessage(tenantB, Guid.NewGuid())));
        }

        // Una señal aceptada por la ingesta del sistema corre en el alcance indicado.
        var widgetB = await InsertWidgetAsync(tenantB, "widget-routed");
        var routedProbeId = Guid.NewGuid();
        var routedWaiter = state.WaitRlsAsync(routedProbeId);
        await ExecuteAsync(host.Services, new SystemRoutedProbeMessage(tenantB, routedProbeId));

        var routedObservation = await routedWaiter.WaitAsync(WaitDeadline, Ct);
        Assert.Equal(tenantB, routedObservation.BoundTenantId);
        Assert.Equal([widgetB], routedObservation.VisibleWidgetIds);
    }

    [Fact]
    public async Task Runs_as_platform_message_executes_without_organization_allows_actor_entry_and_rejects_non_null_tenant_id()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var widgetA = await InsertWidgetAsync(tenantA, "widget-actor-a");
        _ = await InsertWidgetAsync(tenantB, "widget-actor-b");

        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state);

        var probeId = Guid.NewGuid();
        var actorWaiter = state.WaitRlsAsync(probeId);
        await ExecuteAsync(host.Services, new PlatformActorProbeMessage(null, probeId, tenantA));

        var observation = await actorWaiter.WaitAsync(WaitDeadline, Ct);
        Assert.Equal(tenantA, observation.BoundTenantId);
        Assert.Equal([widgetA], observation.VisibleWidgetIds);

        // Una señal de Plataforma adulterada queda fuera antes de ejecutar el consumidor.
        var tamperedProbeId = Guid.NewGuid();
        var reader = new DispatchMessageReader(host.Services.GetRequiredService<QueuedMessageCatalog>());
        var body = JsonSerializer.SerializeToUtf8Bytes(new PlatformActorProbeMessage(tenantA, tamperedProbeId, tenantA));
        Assert.Equal(DispatchReadStatus.Invalid, reader.Read(RunnerProbeContributor.PlatformActorIdentity,
            1, QueuesRegistration.WorkQueueName, tenantA, body).Status);
        Assert.Equal(0, state.PlatformActorConsumeCalls(tamperedProbeId));
        Assert.Equal(0, state.PlatformActorGiveUpCalls(tamperedProbeId));
    }

    [Fact]
    public async Task Failed_business_result_finishes_without_retrying_or_calling_give_up()
    {
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state);

        var probeId = Guid.NewGuid();
        var handled = state.WaitBusinessFailureAsync(probeId);

        await ExecuteAsync(host.Services, new BusinessFailureProbeMessage(null, probeId));
        await handled.WaitAsync(WaitDeadline, Ct);

        Assert.Equal(1, state.BusinessFailureCalls(probeId));
        Assert.Equal(0, state.BusinessFailureGiveUps(probeId));
    }

    [Fact]
    public async Task More_than_twenty_five_retries_call_give_up_once_in_a_new_scope_without_disclosing_exception_details()
    {
        var tenantId = Guid.NewGuid();
        var widgetId = await InsertWidgetAsync(tenantId, "widget-giveup");

        var keyRing = new SwitchableKeyRing(initial: false);
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state, extraKeyRing: keyRing);

        var probeId = Guid.NewGuid();
        var giveUpWaiter = state.WaitGiveUpAsync(probeId);

        var message = new ThrowingProbeMessage(tenantId, probeId);
        var runner = host.Services.GetRequiredService<QueuedMessageRunner>();
        var definition = host.Services.GetRequiredService<QueuedMessageCatalog>().GetRequired(message.GetType());
        Assert.False(await runner.CanDispatchAsync(definition, Ct));
        Assert.Equal(0, state.ThrowingConsumeCalls(probeId));
        keyRing.SetMatches(true);
        Assert.True(await runner.CanDispatchAsync(definition, Ct));
        for (var attempt = 1; attempt <= definition.RetryDelays.Count + 1; attempt++)
        {
            var failure = await runner.RunAttemptAsync(message, definition, attempt, Ct);
            Assert.NotNull(failure);
            Assert.Equal(nameof(InvalidOperationException), failure.ExceptionType);
            Assert.False(failure.GiveUpFailed);
        }

        var giveUp = await giveUpWaiter.WaitAsync(TimeSpan.FromSeconds(55), Ct);

        Assert.Equal(1 + LongRetryCount, state.ThrowingConsumeCalls(probeId));
        Assert.Equal(1, state.ThrowingGiveUpCalls(probeId));
        Assert.True(giveUp.RanInDistinctScope);
        Assert.Equal(tenantId, giveUp.BoundTenantId);
        Assert.Equal([widgetId], giveUp.VisibleWidgetIds);
    }

    private WebApplicationFactory<Program> CreateRunnerHost(
        RunnerProbeState state,
        SwitchableKeyRing? extraKeyRing = null,
        ArquitecturaBaseMultitenant.Domain.Users.Access? simulatedAccess = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton(state);
                services.AddSingleton<IQueuedMessageContributor, RunnerProbeContributor>();
                services.AddScoped<IQueuedMessageConsumer<RlsProbeMessage>, RlsProbeConsumer>();
                services.AddScoped<IQueuedMessageConsumer<SystemRoutedProbeMessage>, SystemRoutedProbeConsumer>();
                services.AddScoped<IQueuedMessageConsumer<KeyRingProbeMessage>, KeyRingProbeConsumer>();
                services.AddScoped<IQueuedMessageConsumer<BusinessFailureProbeMessage>, BusinessFailureProbeConsumer>();
                services.AddScoped<IQueuedMessageConsumer<ThrowingProbeMessage>, ThrowingProbeConsumer>();
                services.AddScoped<IQueuedMessageConsumer<PlatformActorProbeMessage>, PlatformActorProbeConsumer>();
                services.AddScoped<ScopeIdentityMarker>();
                if (simulatedAccess is { } access)
                {
                    services.AddScoped<ICurrentUser>(_ => new FixedAccessCurrentUser(access));
                }

                if (extraKeyRing is not null)
                {
                    services.AddSingleton<IKeyRingReadiness>(extraKeyRing);
                }
            });
        });

    private static async Task ExecuteAsync<TMessage>(IServiceProvider services, TMessage message)
        where TMessage : class, IQueuedMessage
    {
        var runner = services.GetRequiredService<QueuedMessageRunner>();
        var definition = services.GetRequiredService<QueuedMessageCatalog>().GetRequired(message.GetType());
        Assert.True(await runner.CanDispatchAsync(definition, Ct));
        Assert.Null(await runner.RunAttemptAsync(message, definition, 1, Ct));
    }

    private static async Task SendInTransactionAsync<TMessage>(IServiceProvider scoped, TMessage message)
        where TMessage : class, IQueuedMessage
    {
        var unitOfWork = scoped.GetRequiredService<IUnitOfWork>();
        var queue = scoped.GetRequiredService<IMessageQueue>();

        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(message, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        Assert.True(result.IsSuccess);
    }

    private static async Task SendDelayedInTransactionAsync<TMessage>(IServiceProvider scoped, TMessage message, TimeSpan delay)
        where TMessage : class, IQueuedMessage
    {
        var unitOfWork = scoped.GetRequiredService<IUnitOfWork>();
        var queue = scoped.GetRequiredService<IMessageQueue>();

        var result = await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await queue.SendAsync(message, delay, ct);
            return Result.Success();
        }, CommitPolicy.OnSuccess, Ct);

        Assert.True(result.IsSuccess);
    }

    private async Task<Guid> InsertWidgetAsync(Guid tenantId, string name)
    {
        var id = Guid.CreateVersion7();
        await using var connection = await RuntimeRoleConnection.OpenAsync(
            factory.RuntimeConnectionString,
            tenantId,
            Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand("""
            INSERT INTO tenant."Widgets" ("TenantId", "Id", "Name", "CreatedAtUtc", "IsDeleted")
            VALUES (@tenantId, @id, @name, @createdAtUtc, false)
            """, connection, transaction);
        command.Parameters.AddWithValue("tenantId", tenantId);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("name", name);
        command.Parameters.AddWithValue("createdAtUtc", new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc));
        await command.ExecuteNonQueryAsync(Ct);
        await transaction.CommitAsync(Ct);
        return id;
    }

    public sealed record RlsProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed record SystemRoutedProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed record KeyRingProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed record BusinessFailureProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed record ThrowingProbeMessage(Guid? TenantId, Guid ProbeId) : IQueuedMessage;

    public sealed record PlatformActorProbeMessage(Guid? TenantId, Guid ProbeId, Guid ActorOrganizationId) : IQueuedMessage;

    public sealed class RunnerProbeContributor : IQueuedMessageContributor
    {
        public const string RlsIdentity = "probe.rls-scope";
        public const string SystemRoutedIdentity = "probe.system-routed";
        public const string KeyRingIdentity = "probe.keyring-defer";
        public const string BusinessFailureIdentity = "probe.business-failure";
        public const string ThrowingIdentity = "probe.throwing-giveup";
        public const string PlatformActorIdentity = "probe.platform-actor";

        public IEnumerable<QueuedMessageDefinition> Messages
        {
            get
            {
                yield return QueuedMessageDefinition.For<RlsProbeMessage>(RlsIdentity, []) with { Function = "deliveries" };
                yield return QueuedMessageDefinition.For<SystemRoutedProbeMessage>(SystemRoutedIdentity, [], allowsSystemRouting: true) with { Function = "deliveries" };
                yield return QueuedMessageDefinition.For<KeyRingProbeMessage>(
                    KeyRingIdentity,
                    [TimeSpan.FromMilliseconds(150)],
                    requiresKeyRing: true) with
                { Function = "deliveries" };
                yield return QueuedMessageDefinition.For<BusinessFailureProbeMessage>(
                    BusinessFailureIdentity,
                    [TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(150)]) with
                { Function = "deliveries" };
                yield return QueuedMessageDefinition.For<ThrowingProbeMessage>(
                    ThrowingIdentity,
                    [.. Enumerable.Repeat(TimeSpan.FromMilliseconds(150), LongRetryCount)],
                    requiresKeyRing: true) with
                { Function = "deliveries" };
                yield return QueuedMessageDefinition.For<PlatformActorProbeMessage>(
                    PlatformActorIdentity,
                    [],
                    runsAsPlatform: true) with
                { Function = "deliveries" };
            }
        }
    }

    public sealed class ScopeIdentityMarker
    {
        public Guid ScopeId { get; } = Guid.NewGuid();
    }

    public sealed record RlsObservation(Guid? BoundTenantId, Guid[] VisibleWidgetIds);

    public sealed record GiveUpObservation(bool RanInDistinctScope, Guid? BoundTenantId, Guid[] VisibleWidgetIds);

    public sealed class RlsProbeConsumer(
        ApplicationDbContext dbContext,
        ITenantContext tenantContext,
        RunnerProbeState state) : IQueuedMessageConsumer<RlsProbeMessage>
    {
        public async Task<Result> ConsumeAsync(RlsProbeMessage message, CancellationToken ct)
        {
            var widgets = await dbContext.Database
                .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM tenant.\"Widgets\" ORDER BY \"Id\"")
                .ToArrayAsync(ct);
            state.CompleteRls(message.ProbeId, new RlsObservation(tenantContext.TenantId, widgets));
            return Result.Success();
        }
    }

    public sealed class SystemRoutedProbeConsumer(
        ApplicationDbContext dbContext,
        ITenantContext tenantContext,
        RunnerProbeState state) : IQueuedMessageConsumer<SystemRoutedProbeMessage>
    {
        public async Task<Result> ConsumeAsync(SystemRoutedProbeMessage message, CancellationToken ct)
        {
            var widgets = await dbContext.Database
                .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM tenant.\"Widgets\" ORDER BY \"Id\"")
                .ToArrayAsync(ct);
            state.CompleteRls(message.ProbeId, new RlsObservation(tenantContext.TenantId, widgets));
            return Result.Success();
        }
    }

    private sealed class FixedAccessCurrentUser(ArquitecturaBaseMultitenant.Domain.Users.Access access) : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();
        public ArquitecturaBaseMultitenant.Domain.Users.Access? Access { get; } = access;
    }

    public sealed class KeyRingProbeConsumer(RunnerProbeState state) : IQueuedMessageConsumer<KeyRingProbeMessage>
    {
        public Task<Result> ConsumeAsync(KeyRingProbeMessage message, CancellationToken ct)
        {
            var callNumber = state.IncrementKeyRingConsume(message.ProbeId);
            if (callNumber == 1)
            {
                throw new InvalidOperationException("First real attempt fails to verify retry budget remained intact.");
            }

            return Task.FromResult(Result.Success());
        }
    }

    public sealed class BusinessFailureProbeConsumer(RunnerProbeState state) : IQueuedMessageConsumer<BusinessFailureProbeMessage>
    {
        public Task<Result> ConsumeAsync(BusinessFailureProbeMessage message, CancellationToken ct)
        {
            state.RecordBusinessFailure(message.ProbeId);
            return Task.FromResult(Result.Failure(Error.Conflict("Probe.RuleDenied", "Rule denied.")));
        }

        public Task GiveUpAsync(BusinessFailureProbeMessage message, CancellationToken ct)
        {
            state.RecordBusinessFailureGiveUp(message.ProbeId);
            return Task.CompletedTask;
        }
    }

    public sealed class ThrowingProbeConsumer(
        ApplicationDbContext dbContext,
        ITenantContext tenantContext,
        ScopeIdentityMarker scopeMarker,
        RunnerProbeState state) : IQueuedMessageConsumer<ThrowingProbeMessage>
    {
        public Task<Result> ConsumeAsync(ThrowingProbeMessage message, CancellationToken ct)
        {
            state.RecordThrowingConsume(message.ProbeId, scopeMarker.ScopeId);
            throw new InvalidOperationException(
                "Secreto Proveedor de juan.perez@example.test / +5491155551234 rechazado.");
        }

        public async Task GiveUpAsync(ThrowingProbeMessage message, CancellationToken ct)
        {
            var visibleWidgets = await dbContext.Database
                .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM tenant.\"Widgets\" ORDER BY \"Id\"")
                .ToArrayAsync(ct);
            state.RecordThrowingGiveUp(message.ProbeId, scopeMarker.ScopeId, tenantContext.TenantId, visibleWidgets);
        }
    }

    public sealed class PlatformActorProbeConsumer(
        ApplicationDbContext dbContext,
        ITenantContext tenantContext,
        IExecutionActorScope actorScope,
        RunnerProbeState state) : IQueuedMessageConsumer<PlatformActorProbeMessage>
    {
        public async Task<Result> ConsumeAsync(PlatformActorProbeMessage message, CancellationToken ct)
        {
            state.RecordPlatformActorConsume(message.ProbeId);
            Assert.Null(tenantContext.TenantId);

            var actor = new ExecutionActor(
                Guid.NewGuid(),
                Access.Business,
                message.ActorOrganizationId,
                "es-AR",
                "America/Argentina/Buenos_Aires")
            {
                TenantKind = TenantKind.Business,
            };

            using (actorScope.Enter(actor))
            {
                var widgets = await dbContext.Database
                    .SqlQuery<Guid>($"SELECT \"Id\" AS \"Value\" FROM tenant.\"Widgets\" ORDER BY \"Id\"")
                    .ToArrayAsync(ct);
                state.CompleteRls(message.ProbeId, new RlsObservation(tenantContext.TenantId, widgets));
            }

            return Result.Success();
        }

        public Task GiveUpAsync(PlatformActorProbeMessage message, CancellationToken ct)
        {
            state.RecordPlatformActorGiveUp(message.ProbeId);
            return Task.CompletedTask;
        }
    }

    public sealed class SwitchableKeyRing(bool initial) : IKeyRingReadiness
    {
        private volatile bool _matches = initial;
        public void SetMatches(bool value) => _matches = value;

        public Task<bool> MatchesAsync(CancellationToken cancellationToken) => Task.FromResult(_matches);
    }

    public sealed class RunnerProbeState
    {
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<RlsObservation>> _rls = new();
        private readonly ConcurrentDictionary<Guid, int> _keyRingCalls = new();
        private readonly ConcurrentDictionary<Guid, int> _businessCalls = new();
        private readonly ConcurrentDictionary<Guid, int> _businessGiveUps = new();
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _businessDone = new();
        private readonly ConcurrentDictionary<Guid, ConcurrentBag<Guid>> _throwingConsumeScopes = new();
        private readonly ConcurrentDictionary<Guid, int> _throwingCalls = new();
        private readonly ConcurrentDictionary<Guid, int> _throwingGiveUps = new();
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<GiveUpObservation>> _giveUpDone = new();
        private readonly ConcurrentDictionary<Guid, int> _platformActorCalls = new();
        private readonly ConcurrentDictionary<Guid, int> _platformActorGiveUps = new();

        public Task<RlsObservation> WaitRlsAsync(Guid probeId) =>
            _rls.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public void CompleteRls(Guid probeId, RlsObservation observation) =>
            _rls.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult(observation);

        public int IncrementKeyRingConsume(Guid probeId) =>
            _keyRingCalls.AddOrUpdate(probeId, 1, static (_, count) => count + 1);

        public int KeyRingConsumeCalls(Guid probeId) =>
            _keyRingCalls.GetValueOrDefault(probeId);

        public void RecordBusinessFailure(Guid probeId)
        {
            _businessCalls.AddOrUpdate(probeId, 1, static (_, count) => count + 1);
            _businessDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult();
        }

        public void RecordBusinessFailureGiveUp(Guid probeId) =>
            _businessGiveUps.AddOrUpdate(probeId, 1, static (_, count) => count + 1);

        public int BusinessFailureCalls(Guid probeId) => _businessCalls.GetValueOrDefault(probeId);

        public int BusinessFailureGiveUps(Guid probeId) => _businessGiveUps.GetValueOrDefault(probeId);

        public Task WaitBusinessFailureAsync(Guid probeId) =>
            _businessDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public void RecordThrowingConsume(Guid probeId, Guid scopeId)
        {
            _throwingCalls.AddOrUpdate(probeId, 1, static (_, count) => count + 1);
            _throwingConsumeScopes.GetOrAdd(probeId, static _ => []).Add(scopeId);
        }

        public void RecordThrowingGiveUp(Guid probeId, Guid giveUpScopeId, Guid? tenantId, Guid[] visibleWidgets)
        {
            _throwingGiveUps.AddOrUpdate(probeId, 1, static (_, count) => count + 1);
            var consumeScopes = _throwingConsumeScopes.GetOrAdd(probeId, static _ => []);
            var distinct = !consumeScopes.Contains(giveUpScopeId);
            _giveUpDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult(new GiveUpObservation(distinct, tenantId, visibleWidgets));
        }

        public int ThrowingConsumeCalls(Guid probeId) => _throwingCalls.GetValueOrDefault(probeId);

        public int ThrowingGiveUpCalls(Guid probeId) => _throwingGiveUps.GetValueOrDefault(probeId);

        public Task<GiveUpObservation> WaitGiveUpAsync(Guid probeId) =>
            _giveUpDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public void RecordPlatformActorConsume(Guid probeId) =>
            _platformActorCalls.AddOrUpdate(probeId, 1, static (_, count) => count + 1);

        public void RecordPlatformActorGiveUp(Guid probeId) =>
            _platformActorGiveUps.AddOrUpdate(probeId, 1, static (_, count) => count + 1);

        public int PlatformActorConsumeCalls(Guid probeId) => _platformActorCalls.GetValueOrDefault(probeId);

        public int PlatformActorGiveUpCalls(Guid probeId) => _platformActorGiveUps.GetValueOrDefault(probeId);
    }
}
