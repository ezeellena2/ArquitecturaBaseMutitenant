using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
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
using Wolverine;
using Wolverine.Runtime.Serialization;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// ADR 0076 §4 y §8 (B7, KAN-439): comprueba de punta a punta <c>QueuedMessageRunner</c>,
/// <c>QueuedMessageConsumerAdapter&lt;T&gt;</c> y <c>QueuedMessageMissingHandler</c> sobre PostgreSQL real:
/// aislamiento RLS por organización y alcance de Plataforma con <c>TenantId</c> nulo, postergación por
/// <see cref="IKeyRingReadiness"/> sin gastar intentos, cierre sin reintento ante <see cref="Result"/> fallido,
/// reintentos con esperas declaradas + <c>GiveUpAsync</c> una sola vez en scope propio + excepción saneada en la cola
/// de muertos sin datos personales, y reagendado + muerte controlada de tipos desconocidos.
/// </summary>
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

        await EnqueueAsync(host.Services, new RlsProbeMessage(tenantA, orgCaseId));
        await EnqueueAsync(host.Services, new RlsProbeMessage(null, platformCaseId));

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
        await using var host = CreateRunnerHost(
            state,
            extraKeyRing: keyRing,
            scheduledPollSeconds: 1,
            keyRingRetrySeconds: 1);

        var probeId = Guid.NewGuid();
        var completed = state.WaitKeyRingCompletedAsync(probeId);

        await EnqueueAsync(host.Services, new KeyRingProbeMessage(null, probeId));

        // Espera dos postergaciones reales del anillo sin tocar al consumidor.
        await keyRing.WaitForChecksAsync(2, WaitDeadline, Ct);
        Assert.Equal(0, state.KeyRingConsumeCalls(probeId));

        // Cuando el anillo pasa a coincidir, el consumidor falla en su 1.er intento real y triunfa en el 2.º:
        // demuestra que las postergaciones del anillo no consumieron el único reintento declarado.
        keyRing.SetMatches(true);

        await completed.WaitAsync(WaitDeadline, Ct);
        Assert.Equal(2, state.KeyRingConsumeCalls(probeId));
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

        // Una ingesta de sistema sin usuario ni alcance activo (p. ej. webhook firmado multi-organización) sí puede encolar
        // una definición que declaró AllowsSystemRouting, y el ejecutor corre el consumidor aislado en esa organización.
        var widgetB = await InsertWidgetAsync(tenantB, "widget-routed");
        var routedProbeId = Guid.NewGuid();
        var routedWaiter = state.WaitRlsAsync(routedProbeId);
        await using (var webhookScope = host.Services.CreateAsyncScope())
        {
            await SendDelayedInTransactionAsync(
                webhookScope.ServiceProvider,
                new SystemRoutedProbeMessage(tenantB, routedProbeId),
                TimeSpan.FromMilliseconds(100));
        }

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
        await using var host = CreateRunnerHost(state, fallbackPollSeconds: 1);

        // 1. Encolado desde la organización A con TenantId nulo: corre sin organización activa y permite IExecutionActorScope.Enter(actorA).
        var probeId = Guid.NewGuid();
        var actorWaiter = state.WaitRlsAsync(probeId);
        await using (var orgScope = host.Services.CreateAsyncScope())
        {
            using var entered = orgScope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantA);
            await SendInTransactionAsync(orgScope.ServiceProvider, new PlatformActorProbeMessage(null, probeId, tenantA));
        }

        var observation = await actorWaiter.WaitAsync(WaitDeadline, Ct);
        Assert.Equal(tenantA, observation.BoundTenantId);
        Assert.Equal([widgetA], observation.VisibleWidgetIds);

        // 2. Un sobre adulterado en la tabla de la cola con TenantId != null para una definición RunsAsPlatform se rechaza en
        // QueuedMessageRunner sin entrar a ninguna organización ni llamar a ConsumeAsync o GiveUpAsync.
        var tamperedProbeId = Guid.NewGuid();
        var tamperedEnvelope = new Envelope
        {
            Id = Guid.NewGuid(),
            MessageType = RunnerProbeContributor.PlatformActorIdentity,
            Data = Encoding.UTF8.GetBytes($"{{\"tenantId\":\"{tenantA:D}\",\"probeId\":\"{tamperedProbeId:D}\",\"actorOrganizationId\":\"{tenantA:D}\"}}"),
            ContentType = "application/json",
            Destination = new Uri($"postgresql://{QueuesRegistration.WorkQueueName}/"),
            SentAt = host.Services.GetRequiredService<TimeProvider>().GetUtcNow(),
        };

        await using (var connection = new NpgsqlConnection(factory.RuntimeConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("""
                INSERT INTO messaging.wolverine_queue_work (id, body, message_type)
                VALUES (@id, @body, @messageType);
                SELECT pg_notify('wolverine_queue_wakeup', 'work');
                """, connection);
            command.Parameters.AddWithValue("id", tamperedEnvelope.Id);
            command.Parameters.AddWithValue("body", EnvelopeSerializer.Serialize(tamperedEnvelope));
            command.Parameters.AddWithValue("messageType", RunnerProbeContributor.PlatformActorIdentity);
            await command.ExecuteNonQueryAsync(Ct);
        }

        var deadLetter = await WaitForDeadLetterAsync(RunnerProbeContributor.PlatformActorIdentity, Ct);
        Assert.Contains("QueuedMessageFailedException", deadLetter.ExceptionType, StringComparison.Ordinal);
        Assert.Contains(RunnerProbeContributor.PlatformActorIdentity, deadLetter.ExceptionMessage, StringComparison.Ordinal);
        Assert.Equal(0, state.PlatformActorConsumeCalls(tamperedProbeId));
        Assert.Equal(0, state.PlatformActorGiveUpCalls(tamperedProbeId));
    }

    [Fact]
    public async Task Failed_business_result_finishes_without_retrying_or_calling_give_up()
    {
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state, scheduledPollSeconds: 1);

        var probeId = Guid.NewGuid();
        var handled = state.WaitBusinessFailureAsync(probeId);

        await EnqueueAsync(host.Services, new BusinessFailureProbeMessage(null, probeId));
        await handled.WaitAsync(WaitDeadline, Ct);

        await Task.Delay(500, Ct);
        Assert.Equal(1, state.BusinessFailureCalls(probeId));
        Assert.Equal(0, state.BusinessFailureGiveUps(probeId));
    }

    [Fact]
    public async Task More_than_twenty_five_retries_respect_the_ring_call_give_up_once_and_sanitize_the_dead_letter()
    {
        var tenantId = Guid.NewGuid();
        var widgetId = await InsertWidgetAsync(tenantId, "widget-giveup");

        var keyRing = new SwitchableKeyRing(initial: false);
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(state, extraKeyRing: keyRing, scheduledPollSeconds: 1, keyRingRetrySeconds: 1);

        var probeId = Guid.NewGuid();
        var giveUpWaiter = state.WaitGiveUpAsync(probeId);

        await EnqueueAsync(host.Services, new ThrowingProbeMessage(tenantId, probeId));
        await keyRing.WaitForChecksAsync(2, WaitDeadline, Ct);
        Assert.Equal(0, state.ThrowingConsumeCalls(probeId));
        keyRing.SetMatches(true);

        var giveUp = await giveUpWaiter.WaitAsync(TimeSpan.FromSeconds(55), Ct);

        Assert.Equal(1 + LongRetryCount, state.ThrowingConsumeCalls(probeId));
        Assert.Equal(1, state.ThrowingGiveUpCalls(probeId));
        Assert.True(giveUp.RanInDistinctScope);
        Assert.Equal(tenantId, giveUp.BoundTenantId);
        Assert.Equal([widgetId], giveUp.VisibleWidgetIds);

        var deadLetter = await WaitForDeadLetterAsync(RunnerProbeContributor.ThrowingIdentity, Ct);
        Assert.Contains("QueuedMessageFailedException", deadLetter.ExceptionType, StringComparison.Ordinal);
        Assert.Contains(RunnerProbeContributor.ThrowingIdentity, deadLetter.ExceptionMessage, StringComparison.Ordinal);
        Assert.Contains(nameof(InvalidOperationException), deadLetter.ExceptionMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("juan.perez@example.test", deadLetter.ExceptionMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("+5491155551234", deadLetter.ExceptionMessage, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Secreto Proveedor", deadLetter.ExceptionMessage, StringComparison.OrdinalIgnoreCase);

        // La cola de muertos vence sola (Queues:DeadLetterRetentionDays, 14 días): el agente de durabilidad borra lo vencido.
        Assert.NotNull(deadLetter.ExpiresUtc);
        var retention = deadLetter.ExpiresUtc.Value - host.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        Assert.InRange(retention, TimeSpan.FromDays(13), TimeSpan.FromDays(14) + TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task Unknown_message_type_is_rescheduled_first_and_moves_to_dead_letter_after_max_age()
    {
        const string unknownType = "future.unknown-v2-message";
        var state = new RunnerProbeState();
        await using var host = CreateRunnerHost(
            state,
            fallbackPollSeconds: 1,
            scheduledPollSeconds: 1,
            unknownRetrySeconds: 1,
            unknownMaxAgeSeconds: 2);

        // Simula un mensaje nuevo encolado con 2 horas de espera (SentAt quedó 2 horas atrás al vencer ScheduleDelay):
        // la copia vieja no debe matarlo en el primer contacto, sino iniciar la ventana de convivencia desde el primer aviso.
        var envelope = new Envelope
        {
            Id = Guid.NewGuid(),
            MessageType = unknownType,
            Data = Encoding.UTF8.GetBytes("{}"),
            ContentType = "application/json",
            Destination = new Uri($"postgresql://{QueuesRegistration.WorkQueueName}/"),
            SentAt = host.Services.GetRequiredService<TimeProvider>().GetUtcNow().AddHours(-2),
        };

        await using (var connection = new NpgsqlConnection(factory.RuntimeConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand("""
                INSERT INTO messaging.wolverine_queue_work (id, body, message_type)
                VALUES (@id, @body, @messageType);
                SELECT pg_notify('wolverine_queue_wakeup', 'work');
                """, connection);
            command.Parameters.AddWithValue("id", envelope.Id);
            command.Parameters.AddWithValue("body", EnvelopeSerializer.Serialize(envelope));
            command.Parameters.AddWithValue("messageType", unknownType);
            await command.ExecuteNonQueryAsync(Ct);
        }

        // Primero se reagenda en wolverine_queue_work_scheduled sin ir directo a muertos; superada la antigüedad máxima (2 s),
        // pasa a wolverine_dead_letters saneado como UnknownMessageType.
        var deadLetter = await WaitForDeadLetterAsync(unknownType, Ct);
        Assert.Contains("QueuedMessageFailedException", deadLetter.ExceptionType, StringComparison.Ordinal);
        Assert.Contains(unknownType, deadLetter.ExceptionMessage, StringComparison.Ordinal);
        Assert.Contains("UnknownMessageType", deadLetter.ExceptionMessage, StringComparison.Ordinal);
        Assert.True(deadLetter.ElapsedBeforeDeadLetter >= TimeSpan.FromSeconds(1.2));
        Assert.NotNull(deadLetter.FailedAtUtc);
    }

    private WebApplicationFactory<Program> CreateRunnerHost(
        RunnerProbeState state,
        SwitchableKeyRing? extraKeyRing = null,
        int fallbackPollSeconds = 30,
        int scheduledPollSeconds = 1,
        int keyRingRetrySeconds = 30,
        int unknownRetrySeconds = 300,
        int unknownMaxAgeSeconds = 3600,
        ArquitecturaBaseMultitenant.Domain.Users.Access? simulatedAccess = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Queues:FallbackPollSeconds", fallbackPollSeconds.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:ScheduledPollSeconds", scheduledPollSeconds.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:KeyRingRetrySeconds", keyRingRetrySeconds.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:UnknownMessageRetrySeconds", unknownRetrySeconds.ToString(CultureInfo.InvariantCulture));
            builder.UseSetting("Queues:UnknownMessageMaxAgeSeconds", unknownMaxAgeSeconds.ToString(CultureInfo.InvariantCulture));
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

    // Un mensaje de una organización sale desde esa organización, como lo encola un servicio después de autorizar.
    private static async Task EnqueueAsync<TMessage>(IServiceProvider services, TMessage message)
        where TMessage : class, IQueuedMessage
    {
        await using var scope = services.CreateAsyncScope();
        using var entered = message.TenantId is { } tenantId
            ? scope.ServiceProvider.GetRequiredService<ITenantScope>().Enter(tenantId)
            : null;
        await SendInTransactionAsync(scope.ServiceProvider, message);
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

    private async Task<(string ExceptionType, string ExceptionMessage, TimeSpan ElapsedBeforeDeadLetter, DateTimeOffset? ExpiresUtc, DateTimeOffset? FailedAtUtc)> WaitForDeadLetterAsync(
        string messageType,
        CancellationToken cancellationToken)
    {
        var started = System.Diagnostics.Stopwatch.StartNew();
        var deadline = started.Elapsed + WaitDeadline;
        await using var connection = new NpgsqlConnection(factory.AdminConnectionString);
        await connection.OpenAsync(cancellationToken);

        while (started.Elapsed < deadline)
        {
            await using var command = new NpgsqlCommand("""
                SELECT coalesce(exception_type, ''), coalesce(exception_message, ''), expires, failed_at
                FROM messaging.wolverine_dead_letters
                WHERE message_type = @messageType
                ORDER BY failed_at DESC NULLS LAST
                LIMIT 1
                """, connection);
            command.Parameters.AddWithValue("messageType", messageType);

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return (reader.GetString(0), reader.GetString(1), started.Elapsed,
                    reader.IsDBNull(2) ? null : reader.GetFieldValue<DateTimeOffset>(2),
                    reader.IsDBNull(3) ? null : reader.GetFieldValue<DateTimeOffset>(3));
            }

            await reader.CloseAsync();
            await Task.Delay(100, cancellationToken);
        }

        throw new TimeoutException($"No llegó ningún sobre '{messageType}' a messaging.wolverine_dead_letters dentro del plazo.");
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
                yield return QueuedMessageDefinition.For<RlsProbeMessage>(RlsIdentity, []);
                yield return QueuedMessageDefinition.For<SystemRoutedProbeMessage>(SystemRoutedIdentity, [], allowsSystemRouting: true);
                yield return QueuedMessageDefinition.For<KeyRingProbeMessage>(
                    KeyRingIdentity,
                    [TimeSpan.FromMilliseconds(150)],
                    requiresKeyRing: true);
                yield return QueuedMessageDefinition.For<BusinessFailureProbeMessage>(
                    BusinessFailureIdentity,
                    [TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(150)]);
                yield return QueuedMessageDefinition.For<ThrowingProbeMessage>(
                    ThrowingIdentity,
                    [.. Enumerable.Repeat(TimeSpan.FromMilliseconds(150), LongRetryCount)],
                    requiresKeyRing: true);
                yield return QueuedMessageDefinition.For<PlatformActorProbeMessage>(
                    PlatformActorIdentity,
                    [],
                    runsAsPlatform: true);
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

            state.CompleteKeyRing(message.ProbeId);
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
        private int _checks;
        private readonly ConcurrentDictionary<int, TaskCompletionSource> _checkWaiters = new();

        public void SetMatches(bool value) => _matches = value;

        public Task<bool> MatchesAsync(CancellationToken cancellationToken)
        {
            var count = Interlocked.Increment(ref _checks);
            foreach (var (threshold, waiter) in _checkWaiters)
            {
                if (count >= threshold)
                {
                    waiter.TrySetResult();
                }
            }

            return Task.FromResult(_matches);
        }

        public Task WaitForChecksAsync(int minimumChecks, TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (Volatile.Read(ref _checks) >= minimumChecks)
            {
                return Task.CompletedTask;
            }

            var waiter = _checkWaiters.GetOrAdd(
                minimumChecks,
                static _ => new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
            if (Volatile.Read(ref _checks) >= minimumChecks)
            {
                waiter.TrySetResult();
            }

            return waiter.Task.WaitAsync(timeout, cancellationToken);
        }
    }

    public sealed class RunnerProbeState
    {
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource<RlsObservation>> _rls = new();
        private readonly ConcurrentDictionary<Guid, int> _keyRingCalls = new();
        private readonly ConcurrentDictionary<Guid, TaskCompletionSource> _keyRingDone = new();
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

        public Task WaitKeyRingCompletedAsync(Guid probeId) =>
            _keyRingDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        public void CompleteKeyRing(Guid probeId) =>
            _keyRingDone.GetOrAdd(probeId, static _ => new(TaskCreationOptions.RunContinuationsAsynchronously))
                .TrySetResult();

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
