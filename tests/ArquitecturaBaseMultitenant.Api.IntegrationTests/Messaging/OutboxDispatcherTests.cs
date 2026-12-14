using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Application.Services.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Npgsql;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// Comprueba despacho, confirmación y reintentos de mensajes pendientes. Protege el backoff, que un mensaje enviado o
/// «Sin confirmar» no vuelva a procesarse y que lo que no llegó al transporte vuelva a la cola (ADR 0066).
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed class OutboxDispatcherTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stop_during_inflight_transport_does_not_cancel_delivery_and_still_confirms_sent()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var clock = CreateClock(); var protector = CreateProtector();
        const string channel = "email-stop-inflight";
        var id = await SeedAsync(context, services.GetRequiredService<IUnitOfWork>(), protector, "inflight", clock, Ct, channel);
        using var stop = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sender = new TestSender
        {
            Key = channel,
            DuringSend = async token =>
        { entered.TrySetResult(); await release.Task.WaitAsync(token); Assert.False(token.IsCancellationRequested); }
        };
        var dispatcher = CreateDispatcher(services, protector, clock);
        var sending = dispatcher.DispatchOnceAsync([sender], stop.Token);
        await entered.Task.WaitAsync(Ct);
        stop.Cancel(); release.TrySetResult();
        Assert.Equal(1, (await sending).Value);
        Assert.Equal(OutboxStatus.Sent, (await context.OutboxMessages.AsNoTracking().SingleAsync(value => value.Id == id, Ct)).Status);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => dispatcher.DispatchOnceAsync([sender], stop.Token));
        Assert.Single(sender.Payloads);
    }

    [Fact]
    public async Task Due_message_is_sent_once_and_marked_sent()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var protector = CreateProtector();
        var clock = CreateClock();
        const string payload = "delivery payload";
        const string channel = "email-dispatch-once-test";
        var id = await SeedAsync(context, unitOfWork, protector, payload, clock, Ct, channel);
        var sender = new TestSender { Key = channel };
        var dispatcher = CreateDispatcher(services, protector, clock);

        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        Assert.Equal(0, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);

        Assert.Equal([payload], sender.Payloads);
        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Sent, saved.Status);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, saved.SentAtUtc);
        Assert.Null(saved.NextAttemptAtUtc);
    }

    [Fact]
    public async Task Failure_retries_with_backoff_and_stops_after_limit()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var protector = CreateProtector();
        var clock = CreateClock();
        var id = await SeedAsync(context, unitOfWork, protector, "retry payload", clock, Ct, "email-retry");
        var sender = new TestSender { Key = "email-retry", Fail = true };
        var dispatcher = CreateDispatcher(services, protector, clock, maxAttempts: 3);

        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        var first = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Pending, first.Status);
        Assert.Equal("Test.Transport.Failed", first.LastErrorCode);
        Assert.Equal(1, first.Attempts);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(30), first.NextAttemptAtUtc);
        Assert.Equal(0, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);

        clock.Advance(TimeSpan.FromSeconds(30));
        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        var second = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(2, second.Attempts);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(60), second.NextAttemptAtUtc);

        clock.Advance(TimeSpan.FromSeconds(60));
        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        var terminal = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Failed, terminal.Status);
        Assert.Equal(3, terminal.Attempts);
        Assert.Null(terminal.NextAttemptAtUtc);
        Assert.Equal(0, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        Assert.Equal(3, sender.Payloads.Count);
    }

    [Fact]
    public async Task Exception_during_the_transport_leaves_it_uncertain_and_never_sends_it_again()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var protector = CreateProtector();
        var clock = CreateClock();
        const string channel = "email-uncertain";
        var id = await SeedAsync(context, services.GetRequiredService<IUnitOfWork>(), protector, "uncertain payload", clock, Ct, channel);
        var sender = new TestSender { Key = channel, Throw = true };
        var dispatcher = CreateDispatcher(services, protector, clock);

        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        clock.Advance(TimeSpan.FromDays(1));
        Assert.Equal(0, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);

        Assert.Single(sender.Payloads);
        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Uncertain, saved.Status);
        Assert.Equal(OutboxDeliveryProcessor.TransportFailedCode, saved.LastErrorCode);
        Assert.Null(saved.NextAttemptAtUtc);
        Assert.Null(saved.LeaseId);
        Assert.Empty(saved.EncryptedPayload);
    }

    [Fact]
    public async Task A_payload_that_cannot_be_opened_goes_back_to_pending_without_calling_the_transport()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var clock = CreateClock();
        const string channel = "email-unreadable";
        // Cifrado con otra clave: esta copia no lo puede abrir.
        var id = await SeedAsync(context, services.GetRequiredService<IUnitOfWork>(), CreateProtector(), "other key", clock, Ct, channel);
        var sender = new TestSender { Key = channel };

        Assert.Equal(1, (await CreateDispatcher(services, CreateProtector(), clock).DispatchOnceAsync([sender], Ct)).Value);

        Assert.Empty(sender.Payloads);
        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Pending, saved.Status);
        Assert.Equal(OutboxDeliveryProcessor.NotStartedCode, saved.LastErrorCode);
        Assert.Equal(1, saved.Attempts);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(30), saved.NextAttemptAtUtc);
        Assert.NotEmpty(saved.EncryptedPayload);
    }

    [Fact]
    public async Task Stop_between_the_claim_and_the_transport_gives_it_back_without_spending_the_attempt()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var protector = CreateProtector();
        var clock = CreateClock();
        const string channel = "email-stop-claimed";
        var id = await SeedAsync(context, services.GetRequiredService<IUnitOfWork>(), protector, "claimed", clock, Ct, channel);
        using var stop = new CancellationTokenSource();
        var sender = new TestSender { Key = channel };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CreateDispatcher(services, protector, clock, afterClaim: stop.Cancel).DispatchOnceAsync([sender], stop.Token));

        Assert.Empty(sender.Payloads);
        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Pending, saved.Status);
        Assert.Equal(0, saved.Attempts);
        Assert.Null(saved.LeaseId);
        // Otra copia lo toma enseguida.
        Assert.Equal(1, (await CreateDispatcher(services, protector, clock).DispatchOnceAsync([sender], Ct)).Value);
        Assert.Equal(OutboxStatus.Sent, (await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct)).Status);
    }

    [Fact]
    public async Task Retry_delay_starts_when_delivery_fails_not_when_batch_was_locked()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var protector = CreateProtector();
        var clock = CreateClock();
        var id = await SeedAsync(context, unitOfWork, protector, "slow delivery", clock, Ct, "email-slow");
        var sender = new TestSender(() =>
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            return Task.CompletedTask;
        })
        { Key = "email-slow", Fail = true };
        var dispatcher = CreateDispatcher(services, protector, clock);

        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);

        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(clock.GetUtcNow().UtcDateTime.AddSeconds(30), saved.NextAttemptAtUtc);
    }

    /// <summary>
    /// KAN-729: un proveedor (Meta, correo) que no contesta nunca. Mientras espera, la reserva ya está confirmada y nadie tiene
    /// la fila tomada; a los <see cref="OutboxOptions.DeliveryTimeoutSeconds"/> del canal se corta, queda «Sin confirmar»
    /// (ADR 0066) y el mensaje siguiente del mismo canal sale.
    /// </summary>
    [Fact]
    public async Task A_provider_that_never_answers_is_cut_at_its_delivery_timeout_without_holding_the_row_and_the_next_goes_out()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var protector = CreateProtector();
        var clock = CreateClock();
        var channel = "hung-" + Guid.NewGuid().ToString("N");
        var hung = await SeedAsync(context, unitOfWork, protector, "hung", clock, Ct, channel);
        clock.Advance(TimeSpan.FromSeconds(1));
        var next = await SeedAsync(context, unitOfWork, protector, "next", clock, Ct, channel);
        var waiting = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var sender = new TestSender
        {
            Key = channel,
            DuringSend = async ct =>
            {
                if (Interlocked.Increment(ref calls) > 1) return;
                waiting.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            },
        };
        var dispatcher = CreateDispatcher(services, protector, clock);

        var first = dispatcher.DispatchOnceAsync([sender], Ct);
        await waiting.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        Assert.True(await RowIsFreeAsync(hung), "The row stays locked while the provider does not answer.");
        clock.Advance(TimeSpan.FromSeconds(new OutboxOptions().DeliveryTimeoutSeconds));

        Assert.Equal(1, (await first.WaitAsync(TimeSpan.FromSeconds(10), Ct)).Value);
        var saved = await context.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == hung, Ct);
        Assert.Equal(OutboxStatus.Uncertain, saved.Status);
        Assert.Equal(OutboxDeliveryProcessor.TransportFailedCode, saved.LastErrorCode);
        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], Ct)).Value);
        Assert.Equal(OutboxStatus.Sent, (await context.OutboxMessages.AsNoTracking()
            .SingleAsync(message => message.Id == next, Ct)).Status);
    }

    /// <summary>Si otra sesión puede tomar la fila sin esperar: ninguna transacción del despacho la tiene.</summary>
    private async Task<bool> RowIsFreeAsync(Guid id)
    {
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(factory.BootstrapConnectionString)
        {
            Database = factory.DatabaseName,
            Pooling = false,
        }.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand(
            """SELECT "Id" FROM platform."OutboxMessages" WHERE "Id" = @id AND "LeaseId" IS NOT NULL FOR UPDATE NOWAIT""",
            connection, transaction);
        command.Parameters.AddWithValue("id", id);
        try
        {
            // La fila reservada aparece (la reserva se confirmó) y se toma sin esperar.
            return await command.ExecuteScalarAsync(Ct) is Guid;
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.LockNotAvailable)
        {
            return false;
        }
    }

    [Fact]
    public async Task Concurrent_dispatcher_skips_locked_message()
    {
        using var client = factory.CreateClient();
        var protector = CreateProtector();
        var clock = CreateClock();
        await using var firstScope = factory.Services.CreateAsyncScope();
        await using var secondScope = factory.Services.CreateAsyncScope();
        var first = firstScope.ServiceProvider;
        var second = secondScope.ServiceProvider;
        var firstContext = first.GetRequiredService<ApplicationDbContext>();
        var firstUnit = first.GetRequiredService<IUnitOfWork>();
        var id = await SeedAsync(firstContext, firstUnit, protector, "concurrent payload", clock, Ct,
            "email-concurrent");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sender = new TestSender(async () =>
        {
            entered.TrySetResult();
            await release.Task.WaitAsync(Ct);
        })
        { Key = "email-concurrent" };
        var firstDispatcher = CreateDispatcher(first, protector, clock);
        var secondDispatcher = CreateDispatcher(second, protector, clock);

        var sending = firstDispatcher.DispatchOnceAsync([sender], Ct);
        await entered.Task.WaitAsync(Ct);
        var skipped = await secondDispatcher.DispatchOnceAsync([sender], Ct);
        release.TrySetResult();

        Assert.Equal(0, skipped.Value);
        Assert.Equal(1, (await sending).Value);
        Assert.Single(sender.Payloads);
        var saved = await firstContext.OutboxMessages.AsNoTracking().SingleAsync(message => message.Id == id, Ct);
        Assert.Equal(OutboxStatus.Sent, saved.Status);
    }

    [Fact]
    public async Task Stopping_after_first_delivery_commits_it_without_resending_on_restart()
    {
        using var client = factory.CreateClient();
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<ApplicationDbContext>();
        var protector = CreateProtector();
        var clock = CreateClock();
        const string channel = "email-stop";
        var unitOfWork = services.GetRequiredService<IUnitOfWork>();
        var firstId = await SeedAsync(context, unitOfWork, protector, "first", clock, Ct, channel);
        var secondId = await SeedAsync(context, unitOfWork, protector, "second", clock, Ct, channel);
        using var stop = new CancellationTokenSource();
        var sender = new TestSender(() =>
        {
            stop.Cancel();
            return Task.CompletedTask;
        })
        { Key = channel };
        var dispatcher = CreateDispatcher(services, protector, clock);

        Assert.Equal(1, (await dispatcher.DispatchOnceAsync([sender], stop.Token)).Value);

        var states = await context.OutboxMessages.AsNoTracking()
            .Where(message => message.Id == firstId || message.Id == secondId)
            .Select(message => message.Status).ToListAsync(Ct);
        Assert.Equal(1, states.Count(status => status == OutboxStatus.Sent));
        Assert.Equal(1, states.Count(status => status == OutboxStatus.Pending));
        Assert.Single(sender.Payloads);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await dispatcher.DispatchOnceAsync([sender], stop.Token));
    }

    private static TestDispatcher CreateDispatcher(IServiceProvider services, PayloadProtector protector,
        FakeTimeProvider clock,
        int maxAttempts = 5, Action? afterClaim = null) =>
        new(services, protector, clock, maxAttempts, afterClaim);

    private sealed class TestDispatcher(IServiceProvider services, PayloadProtector protector, FakeTimeProvider clock, int maxAttempts,
        Action? afterClaim)
    {
        public async Task<Result<int>> DispatchOnceAsync(IReadOnlyCollection<IChannelSender> senders, CancellationToken ct)
        {
            var scopeFactory = new DispatchScopeFactory(services, protector, clock, maxAttempts, afterClaim);
            var drain = new OutboxDrain(scopeFactory, clock, Options.Create(new OutboxOptions { MaxAttempts = maxAttempts }), []);
            return Result.Success(await drain.ProcessOnceAsync(senders, ct));
        }
    }

    private sealed class DispatchScopeFactory(IServiceProvider services, PayloadProtector protector, FakeTimeProvider clock, int maxAttempts, Action? afterClaim)
        : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => new DispatchScope(services.CreateScope(), protector, clock, maxAttempts, afterClaim, this);
    }
    private sealed class DispatchScope(IServiceScope inner, PayloadProtector protector, FakeTimeProvider clock, int maxAttempts, Action? afterClaim, IServiceScopeFactory scopeFactory)
        : IServiceScope, IServiceProvider
    {
        public IServiceProvider ServiceProvider => this;
        public object? GetService(Type type) => type == typeof(OutboxDeliveryProcessor)
            ? new OutboxDeliveryProcessor(scopeFactory, protector, clock, Options.Create(new OutboxOptions { MaxAttempts = maxAttempts }),
                NullLogger<OutboxDeliveryProcessor>.Instance)
            : type == typeof(IOutboxDispatchService)
                ? new ClaimHook(new OutboxDispatchService(inner.ServiceProvider.GetRequiredService<IUnitOfWork>(),
                    new OutboxDispatchStore(inner.ServiceProvider.GetRequiredService<ApplicationDbContext>(), clock,
                        Options.Create(new OutboxOptions { MaxAttempts = maxAttempts }), inner.ServiceProvider.GetRequiredService<IAfterCommit>(),
                        inner.ServiceProvider.GetRequiredService<OutboxMetrics>(), new OutboxFairnessCursor()), [], clock, NullLogger<OutboxDispatchService>.Instance), afterClaim)
                : inner.ServiceProvider.GetService(type);
        public void Dispose() => inner.Dispose();
    }

    /// <summary>Deja hacer algo (como apagar la Api) justo después de confirmar la reserva y antes del transporte.</summary>
    private sealed class ClaimHook(IOutboxDispatchService inner, Action? afterClaim) : IOutboxDispatchService
    {
        public Task<Result<IReadOnlyList<OutboxExpiredMessage>>> ExpireNextBatchAsync(IReadOnlyCollection<string> channels, CancellationToken ct) =>
            inner.ExpireNextBatchAsync(channels, ct);
        public Task<Result> RecordExpiredAsync(string channel, Guid messageId, DateTime expiredAtUtc, CancellationToken ct) =>
            inner.RecordExpiredAsync(channel, messageId, expiredAtUtc, ct);
        public async Task<Result<OutboxDispatchClaim?>> ClaimNextAsync(IReadOnlyCollection<string> channels, CancellationToken ct)
        {
            var claim = await inner.ClaimNextAsync(channels, ct);
            if (claim.Value is not null) afterClaim?.Invoke();
            return claim;
        }
        public Task<Result> CompleteAsync(Guid messageId, Guid leaseId, OutboxDeliveryReceipt receipt, CancellationToken ct) =>
            inner.CompleteAsync(messageId, leaseId, receipt, ct);
        public Task<Result> ReleaseAsync(Guid messageId, Guid leaseId, CancellationToken ct) => inner.ReleaseAsync(messageId, leaseId, ct);
    }

    private static PayloadProtector CreateProtector() =>
        new PayloadProtector(new EphemeralDataProtectionProvider());

    private static FakeTimeProvider CreateClock() =>
        new(new DateTimeOffset(2026, 9, 29, 12, 0, 0, TimeSpan.Zero));

    private static async Task<Guid> SeedAsync(ApplicationDbContext context, IUnitOfWork unitOfWork,
        PayloadProtector protector, string payload, FakeTimeProvider clock, CancellationToken cancellationToken,
        string channel = OutboxChannel.Email)
    {
        Guid id = Guid.Empty;
        await unitOfWork.ExecuteInTransactionAsync(ct =>
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var message = OutboxMessage.Enqueue(channel, protector.Protect(payload),
                nowUtc, discardAfterUtc: nowUtc.AddDays(1));
            id = message.Id;
            context.OutboxMessages.Add(message);
            return Task.FromResult(Result.Success());
        }, CommitPolicy.OnSuccess, cancellationToken);
        return id;
    }

    /// <summary>Un transporte que clasifica como el de correo: <see cref="Fail"/> no salió (se reintenta); <see cref="Throw"/> se cortó.</summary>
    private sealed class TestSender(Func<Task>? beforeSend = null) : IChannelReceiptSender
    {
        public string Key { get; init; } = OutboxChannel.Email;

        public bool Fail { get; init; }
        public bool Throw { get; init; }
        public Func<CancellationToken, Task>? DuringSend { get; init; }

        public List<string> Payloads { get; } = [];

        public async Task<OutboxDeliveryReceipt> SendWithReceiptAsync(string payload, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Payloads.Add(payload);
            if (DuringSend is not null) await DuringSend(cancellationToken);
            if (beforeSend is not null)
            {
                await beforeSend();
            }

            if (Throw) throw new InvalidOperationException("Test transport failure.");
            return Fail ? OutboxDeliveryReceipt.Rejected("Test.Transport.Failed", retryable: true) : OutboxDeliveryReceipt.Accepted();
        }

        public Task SendAsync(string payload, CancellationToken cancellationToken) => SendWithReceiptAsync(payload, cancellationToken);
    }
}
