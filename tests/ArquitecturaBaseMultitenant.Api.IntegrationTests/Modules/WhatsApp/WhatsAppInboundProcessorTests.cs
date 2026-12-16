using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Inbound;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Modules.WhatsApp;

public sealed class WhatsAppInboundProcessorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 8, 12, 0, 0, TimeSpan.Zero));
    private readonly Probe _probe = new();
    private WebApplicationFactory<Program> Host(bool consumer = true) => factory.WithWebHostBuilder(builder =>
    {
        builder.UseSetting("WhatsApp:PhoneNumberId", "fixture-number");
        builder.UseSetting("WhatsApp:AccessToken", "fixture-access");
        builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
        builder.UseSetting("WhatsApp:InboundMaxAttempts", "2");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(_clock);
            services.RemoveAll<IWhatsAppInboundConsumer>();
            services.RemoveAll<IExternalLoginLock>();
            services.AddScoped<IExternalLoginLock>(provider => new ObservedPhoneLock(new ExternalLoginLock(provider.GetRequiredService<ApplicationDbContext>()), _probe));
            if (consumer) services.AddScoped<IWhatsAppInboundConsumer>(provider => new Consumer(provider.GetRequiredService<ApplicationDbContext>(), _probe, _clock));
        });
    });

    [Fact]
    public async Task Missing_consumer_never_claims_or_consumes_pending_input()
    {
        await using var app = Host(false); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var id = await SeedAsync(app.Services);
        await using var scope = app.Services.CreateAsyncScope();
        Assert.Null((await Service(scope.ServiceProvider).ClaimAsync(Ct)).Value);
        var row = await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == id, Ct);
        Assert.Equal(0, row.Attempts); Assert.Null(row.LeaseId); Assert.Null(row.ProcessedAtUtc);
    }

    [Fact]
    public async Task Lease_expired_while_waiting_for_identity_lock_never_invokes_consumer()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var id = await SeedAsync(app.Services);
        await using var claiming = app.Services.CreateAsyncScope();
        var claim = (await Service(claiming.ServiceProvider).ClaimAsync(Ct)).Value!;
        var locked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var holding = TransactionAsync(app.Services, async (provider, ct) =>
        {
            await provider.GetRequiredService<IExternalLoginLock>().LockPhoneAsync(PhoneNumber.Create("+5491134567890").Value, ct);
            locked.SetResult(); await release.Task.WaitAsync(ct);
        });
        await locked.Task.WaitAsync(Ct);
        _probe.WaitingPhone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var processing = app.Services.CreateAsyncScope();
        var work = Service(processing.ServiceProvider).ProcessAsync(claim, Ct);
        await _probe.WaitingPhone.Task.WaitAsync(Ct);
        Assert.False(work.IsCompleted);
        _clock.Advance(TimeSpan.FromMinutes(3)); release.SetResult();
        await holding; Assert.True((await work).IsSuccess);
        Assert.Empty(_probe.Contexts);
        await using var read = app.Services.CreateAsyncScope();
        var context = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        Assert.Null((await context.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == id, Ct)).ProcessedAtUtc);
        Assert.Equal(0, await context.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
    }

    [Fact]
    public async Task Only_a_retryable_failure_owns_a_delayed_drain_and_a_stale_lease_cannot_schedule_another()
    {
        var queue = new WhatsAppOrganizationInboundTests.WaitingNoticeQueue();
        await using var source = Host();
        await using var app = source.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IMessageQueue>(queue))));
        await ResetQueueAsync(app.Services);
        var id = await SeedAsync(app.Services);
        await using var scope = app.Services.CreateAsyncScope();
        var service = Service(scope.ServiceProvider);
        var claim = (await service.ClaimAsync(Ct)).Value!;
        Assert.Equal(id, claim.MessageId);
        Assert.True((await service.FailAsync(claim, Ct)).IsSuccess);
        Assert.True((await service.FailAsync(claim, Ct)).IsSuccess);
        var signal = Assert.Single(queue.Inbound);
        var retry = scope.ServiceProvider.GetRequiredService<IWhatsAppInboundSettings>().RetryDelay;
        Assert.Equal(retry, signal.Delay);
        Assert.Null(signal.Message.TenantId);
        _clock.Advance(retry);
        var last = (await service.ClaimAsync(Ct)).Value!;
        Assert.Equal(id, last.MessageId);
        Assert.True((await service.FailAsync(last, Ct)).IsSuccess);
        Assert.Single(queue.Inbound);
        Assert.Null((await service.ClaimAsync(Ct)).Value);
    }

    [Fact]
    public async Task Lease_expired_during_consumer_rolls_back_effect_and_waits_for_backoff()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var id = await SeedAsync(app.Services); _probe.ExpireDuringConsumer = id;
        Assert.Equal(0, await Worker(app.Services).ProcessPendingAsync(Ct));
        await using var read = app.Services.CreateAsyncScope();
        var context = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await context.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == id, Ct);
        Assert.Null(row.ProcessedAtUtc); Assert.Null(row.LeaseId); Assert.Equal(1, row.Attempts);
        Assert.True(row.NextAttemptAtUtc > _clock.GetUtcNow().UtcDateTime);
        Assert.Equal(0, await context.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
        Assert.Null((await Service(read.ServiceProvider).ClaimAsync(Ct)).Value);
    }

    [Fact]
    public async Task Concurrent_claims_restart_expiry_and_stale_workers_keep_one_atomic_effect()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var firstId = await SeedAsync(app.Services, phone: "+5491134567891");
        var secondId = await SeedAsync(app.Services, phone: "+5491134567892");
        await using var first = app.Services.CreateAsyncScope(); await using var second = app.Services.CreateAsyncScope();
        var claims = await Task.WhenAll(Service(first.ServiceProvider).ClaimAsync(Ct), Service(second.ServiceProvider).ClaimAsync(Ct));
        Assert.NotNull(claims[0].Value); Assert.NotNull(claims[1].Value);
        Assert.NotEqual(claims[0].Value!.MessageId, claims[1].Value!.MessageId);
        await Service(second.ServiceProvider).ProcessAsync(claims[1].Value!, Ct);
        await using var restart = app.Services.CreateAsyncScope();
        Assert.Null((await Service(restart.ServiceProvider).ClaimAsync(Ct)).Value);
        _clock.Advance(TimeSpan.FromMinutes(3));
        var recovered = (await Service(restart.ServiceProvider).ClaimAsync(Ct)).Value!;
        Assert.Equal(claims[0].Value!.MessageId, recovered.MessageId);
        Assert.NotEqual(claims[0].Value!.LeaseId, recovered.LeaseId);
        await Service(first.ServiceProvider).ProcessAsync(claims[0].Value!, Ct);
        await Service(restart.ServiceProvider).ProcessAsync(recovered, Ct);
        await Service(first.ServiceProvider).ProcessAsync(claims[0].Value!, Ct);
        await using var read = app.Services.CreateAsyncScope();
        var context = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var rows = await context.Set<WhatsAppMessage>().AsNoTracking().Where(value => value.Id == firstId || value.Id == secondId).ToArrayAsync(Ct);
        Assert.All(rows, value => Assert.NotNull(value.ProcessedAtUtc));
        Assert.Equal(2, await context.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
    }

    [Fact]
    public async Task Poison_rolls_back_effects_has_backoff_and_exhaustion_does_not_block_next_message()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var poison = await SeedAsync(app.Services, phone: "+5491134567890"); _probe.Poison = poison;
        var sameContactBlocked = await SeedAsync(app.Services, phone: "+5491134567890");
        var healthyOtherContact = await SeedAsync(app.Services, phone: "+5491134567891");
        var worker = Worker(app.Services);
        Assert.Equal(1, await worker.ProcessPendingAsync(Ct));
        await using (var read = app.Services.CreateAsyncScope())
        {
            var context = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var failed = await context.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == poison, Ct);
            Assert.Equal(1, failed.Attempts); Assert.Equal(WhatsAppMessageStatus.Failed, failed.Status); Assert.NotNull(failed.NextAttemptAtUtc);
            // El siguiente mensaje del mismo contacto espera detrás del fallo reintentable; otro contacto sí avanza.
            Assert.Null((await context.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == sameContactBlocked, Ct)).ProcessedAtUtc);
            Assert.NotNull((await context.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == healthyOtherContact, Ct)).ProcessedAtUtc);
            Assert.Equal(1, await context.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
        }
        _clock.Advance(TimeSpan.FromSeconds(7));
        // Agota el 2.º intento de poison (NextAttemptAtUtc queda en null) y en la misma pasada destraba al mismo contacto.
        Assert.Equal(1, await worker.ProcessPendingAsync(Ct));
        await using var final = app.Services.CreateAsyncScope();
        var finalContext = final.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var exhausted = await finalContext.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == poison, Ct);
        Assert.Equal(2, exhausted.Attempts); Assert.Null(exhausted.NextAttemptAtUtc);
        Assert.NotNull((await finalContext.Set<WhatsAppMessage>().AsNoTracking().SingleAsync(value => value.Id == sameContactBlocked, Ct)).ProcessedAtUtc);
        Assert.Equal(2, await finalContext.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
    }

    [Fact]
    public async Task Same_contact_messages_preserve_arrival_order_across_concurrent_replicas()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var first = await SeedAsync(app.Services, phone: "+5491134567893", occurredOffsetSeconds: 1);
        var second = await SeedAsync(app.Services, phone: "+5491134567893", occurredOffsetSeconds: 2);
        var other = await SeedAsync(app.Services, phone: "+5491134567894", occurredOffsetSeconds: 3);

        await using var replicaA = app.Services.CreateAsyncScope();
        await using var replicaB = app.Services.CreateAsyncScope();
        await using var replicaC = app.Services.CreateAsyncScope();

        var claimA = (await Service(replicaA.ServiceProvider).ClaimAsync(Ct)).Value;
        var claimB = (await Service(replicaB.ServiceProvider).ClaimAsync(Ct)).Value;
        var claimC = (await Service(replicaC.ServiceProvider).ClaimAsync(Ct)).Value;

        Assert.NotNull(claimA);
        Assert.NotNull(claimB);
        Assert.Null(claimC);
        Assert.Equal([first, other], new[] { claimA!.MessageId, claimB!.MessageId });

        Assert.True((await Service(replicaA.ServiceProvider).ProcessAsync(claimA, Ct)).IsSuccess);
        var unlocked = (await Service(replicaC.ServiceProvider).ClaimAsync(Ct)).Value;
        Assert.NotNull(unlocked);
        Assert.Equal(second, unlocked!.MessageId);
        Assert.True((await Service(replicaC.ServiceProvider).ProcessAsync(unlocked, Ct)).IsSuccess);
        Assert.True((await Service(replicaB.ServiceProvider).ProcessAsync(claimB, Ct)).IsSuccess);
    }

    [Fact]
    public async Task Disabled_platform_channel_postpones_message_without_spending_attempts()
    {
        await using var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("WhatsApp:ProcessInboundInBackground", "false");
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(_clock);
                services.RemoveAll<IWhatsAppInboundSettings>();
                services.AddSingleton<IWhatsAppInboundSettings>(new DisabledPlatformInboundSettings());
                services.RemoveAll<IWhatsAppInboundConsumer>();
                services.AddScoped<IWhatsAppInboundConsumer>(provider => new Consumer(provider.GetRequiredService<ApplicationDbContext>(), _probe, _clock));
            });
        });
        using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        var id = await SeedAsync(app.Services, phone: "+5491134567895");

        await using var scope = app.Services.CreateAsyncScope();
        var claim = (await Service(scope.ServiceProvider).ClaimAsync(Ct)).Value!;
        Assert.NotNull(claim);
        Assert.True((await Service(scope.ServiceProvider).ProcessAsync(claim, Ct)).IsSuccess);

        await using var read = app.Services.CreateAsyncScope();
        var row = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>()
            .AsNoTracking().SingleAsync(value => value.Id == id, Ct);
        Assert.Equal(0, row.Attempts);
        Assert.Equal(WhatsAppMessageStatus.Pending, row.Status);
        Assert.Null(row.LeaseId);
        Assert.Null(row.LeaseUntilUtc);
        Assert.Null(row.ProcessedAtUtc);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddMinutes(15), row.NextAttemptAtUtc);
        Assert.Empty(_probe.Contexts);
    }

    [Fact]
    public async Task Reassigned_contact_never_transfers_original_or_anonymous_history()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        Guid original = Guid.Empty; Guid methodId = Guid.Empty; Guid current = Guid.Empty;
        await TransactionAsync(app.Services, async (provider, ct) =>
        {
            var users = provider.GetRequiredService<IUserRepository>();
            original = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            current = (await users.CreateAsync(null, "es-AR", "America/Argentina/Buenos_Aires", ct)).Id;
            var method = LoginMethod.CreatePhone(original, PhoneNumber.Create("+5491134567890").Value);
            method.Verify(_clock.GetUtcNow().UtcDateTime); methodId = method.Id;
            provider.GetRequiredService<ILoginMethodRepository>().Add(method);
        });
        var owned = await SeedAsync(app.Services, original, methodId);
        var anonymous = await SeedAsync(app.Services);
        await TransactionAsync(app.Services, async (provider, ct) =>
        {
            var context = provider.GetRequiredService<ApplicationDbContext>();
            context.LoginMethods.Remove(await context.LoginMethods.SingleAsync(value => value.Id == methodId, ct));
            var nextMethod = LoginMethod.CreatePhone(current, PhoneNumber.Create("+5491134567890").Value);
            nextMethod.Verify(_clock.GetUtcNow().UtcDateTime); context.LoginMethods.Add(nextMethod);
            foreach (var contact in await context.Set<WhatsAppContact>().ToArrayAsync(ct)) contact.Link(nextMethod.Id, current);
        });
        await Worker(app.Services).ProcessPendingAsync(Ct);
        var prior = Assert.Single(_probe.Contexts, value => value.Message.Id == owned);
        Assert.Equal(original, prior.Message.OriginalUserId);
        Assert.Equal(original, prior.OriginalAccount?.Id);
        Assert.Null(prior.OriginalMethod); Assert.False(prior.OriginalMethodAvailable);
        var unknown = Assert.Single(_probe.Contexts, value => value.Message.Id == anonymous);
        Assert.Null(unknown.Message.OriginalUserId); Assert.Null(unknown.OriginalAccount); Assert.False(unknown.OriginalMethodAvailable);
        Assert.Equal(current, unknown.Contact?.UserId);
        await using var read = app.Services.CreateAsyncScope();
        var entity = read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Model.FindEntityType(typeof(WhatsAppMessage))!;
        Assert.Equal(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Throw, entity.FindProperty(nameof(WhatsAppMessage.OriginalUserId))!.GetAfterSaveBehavior());
        Assert.DoesNotContain(entity.GetForeignKeys(), key => key.Properties.Any(property => property.Name == nameof(WhatsAppMessage.OriginalMethodId)));
    }

    [Fact]
    public async Task Burst_of_more_than_one_batch_drains_all_pending_messages_in_one_iteration()
    {
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        await SeedBurstAsync(app.Services, 120);
        var processed = await Worker(app.Services).ProcessPendingAsync(Ct);
        Assert.Equal(120, processed);
        await using var read = app.Services.CreateAsyncScope();
        var context = read.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var remaining = await context.Set<WhatsAppMessage>().AsNoTracking()
            .CountAsync(value => value.PhoneNumberId == "fixture-number" && value.ProcessedAtUtc == null, Ct);
        Assert.Equal(0, remaining);
        Assert.Equal(120, await context.OutboxMessages.CountAsync(value => value.Channel == _probe.Channel, Ct));
    }

    [Fact]
    public async Task Inbound_message_goes_before_a_backlog_of_delivery_statuses()
    {
        // Una difusión grande deja miles de «entregado» y «leído» en la cola: lo que una persona escribe después no espera
        // detrás de ellos (KAN-63, M2). El lote de 50 toma primero lo entrante y los ecos.
        await using var app = Host(); using var client = app.CreateClient();
        await ResetQueueAsync(app.Services);
        await SeedDeliveriesAsync(app.Services, 200);
        _clock.Advance(TimeSpan.FromSeconds(1));
        var inbound = await SeedAsync(app.Services, phone: "+5491134567896");

        var (claimed, _) = await Worker(app.Services).ProcessBatchAsync(Ct);

        Assert.Equal(50, claimed);
        Assert.Equal(inbound, _probe.Contexts[0].Message.Id);
        await using var read = app.Services.CreateAsyncScope();
        var row = await read.ServiceProvider.GetRequiredService<ApplicationDbContext>().Set<WhatsAppMessage>().AsNoTracking()
            .SingleAsync(value => value.Id == inbound, Ct);
        Assert.NotNull(row.ProcessedAtUtc);
    }

    private WhatsAppInboundDrain Worker(IServiceProvider provider) => new(
        provider.GetRequiredService<IServiceScopeFactory>(),
        Options.Create(new WhatsAppOptions { PhoneNumberId = "fixture-number", InboundMaxAttempts = 2 }), [], _clock, NullLogger<WhatsAppInboundDrain>.Instance);
    private static IWhatsAppInboundService Service(IServiceProvider provider) => provider.GetRequiredService<IWhatsAppInboundService>();
    private static Task ResetQueueAsync(IServiceProvider services) => TransactionAsync(services, async (provider, ct) =>
    {
        var context = provider.GetRequiredService<ApplicationDbContext>();
        // Cada caso de esta clase comparte el contenedor, pero conserva su propia cola y efectos.
        context.Set<WhatsAppMessage>().RemoveRange(await context.Set<WhatsAppMessage>().Where(value => value.PhoneNumberId == "fixture-number").ToArrayAsync(ct));
    });
    private async Task<Guid> SeedAsync(IServiceProvider provider, Guid? owner = null, Guid? method = null,
        string phone = "+5491134567890", int occurredOffsetSeconds = 0)
    {
        var id = Guid.Empty;
        await TransactionAsync(provider, (scope, _) =>
        {
            var context = scope.GetRequiredService<ApplicationDbContext>();
            var contact = WhatsAppContact.Create(PhoneNumber.Create(phone).Value, _clock.GetUtcNow().UtcDateTime);
            return SeedCoreAsync(context, contact, owner, method, occurredOffsetSeconds);
        });
        return id;
        async Task SeedCoreAsync(ApplicationDbContext context, WhatsAppContact candidate, Guid? original, Guid? originalMethod, int offsetSeconds)
        {
            var contact = await context.Set<WhatsAppContact>().SingleOrDefaultAsync(value => value.WaId == candidate.WaId, Ct);
            if (contact is null) { contact = candidate; context.Set<WhatsAppContact>().Add(contact); }
            var nowUtc = _clock.GetUtcNow().UtcDateTime;
            var row = WhatsAppMessage.Create("fixture-number", Guid.NewGuid().ToString("N"), "inbound", WhatsAppMessageDirection.Inbound,
                WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, nowUtc.AddSeconds(offsetSeconds), nowUtc,
                contact.Id, originalUserId: original, originalMethodId: originalMethod);
            context.Set<WhatsAppMessage>().Add(row); id = row.Id;
        }
    }
    private Task SeedBurstAsync(IServiceProvider provider, int count) => TransactionAsync(provider, async (scope, ct) =>
    {
        var context = scope.GetRequiredService<ApplicationDbContext>();
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        var candidate = WhatsAppContact.Create(PhoneNumber.Create("+5491134567890").Value, nowUtc);
        var contact = await context.Set<WhatsAppContact>().SingleOrDefaultAsync(value => value.WaId == candidate.WaId, ct);
        if (contact is null) { contact = candidate; context.Set<WhatsAppContact>().Add(contact); }
        for (var index = 0; index < count; index++)
        {
            context.Set<WhatsAppMessage>().Add(WhatsAppMessage.Create("fixture-number", Guid.NewGuid().ToString("N"), "inbound",
                WhatsAppMessageDirection.Inbound, WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, nowUtc, nowUtc, contact.Id));
        }
    });
    private Task SeedDeliveriesAsync(IServiceProvider provider, int count) => TransactionAsync(provider, (scope, _) =>
    {
        var context = scope.GetRequiredService<ApplicationDbContext>();
        var nowUtc = _clock.GetUtcNow().UtcDateTime;
        // A la cola le alcanza el tipo de la fila para ordenarla; el número de la organización no cambia el turno.
        for (var index = 0; index < count; index++)
        {
            context.Set<WhatsAppMessage>().Add(WhatsAppMessage.Create("fixture-number", Guid.NewGuid().ToString("N"),
                WhatsAppMessage.DeliveryDeliveredEventType, WhatsAppMessageDirection.Outbound, WhatsAppMessageKind.Delivery,
                WhatsAppMessageStatus.Pending, nowUtc, nowUtc, outboxMessageId: Guid.NewGuid()));
        }
        return Task.CompletedTask;
    });
    private static async Task TransactionAsync(IServiceProvider services, Func<IServiceProvider, CancellationToken, Task> work)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(async ct =>
        { await work(scope.ServiceProvider, ct); return Result.Success(); }, CommitPolicy.OnSuccess, Ct);
    }
    private sealed class Probe
    {
        internal string Channel { get; } = "inbound-proof-" + Guid.NewGuid().ToString("N");
        internal Guid? Poison { get; set; }
        internal Guid? ExpireDuringConsumer { get; set; }
        internal TaskCompletionSource? WaitingPhone { get; set; }
        internal List<WhatsAppInboundContext> Contexts { get; } = [];
    }
    private sealed class Consumer(ApplicationDbContext context, Probe probe, TimeProvider clock) : IWhatsAppInboundConsumer
    {
        public Task ConsumeAsync(WhatsAppInboundContext value, CancellationToken ct)
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            context.OutboxMessages.Add(OutboxMessage.Enqueue(probe.Channel, "encrypted-test-effect", nowUtc, discardAfterUtc: nowUtc.AddHours(24)));
            if (value.Message.Id == probe.Poison) throw new InvalidOperationException("Fixture poison.");
            if (value.Message.Id == probe.ExpireDuringConsumer) ((FakeTimeProvider)clock).Advance(TimeSpan.FromMinutes(3));
            probe.Contexts.Add(value); return Task.CompletedTask;
        }
    }
    private sealed class ObservedPhoneLock(IExternalLoginLock inner, Probe probe) : IExternalLoginLock
    {
        public Task LockPhoneAsync(PhoneNumber phone, CancellationToken cancellationToken)
        { probe.WaitingPhone?.TrySetResult(); return inner.LockPhoneAsync(phone, cancellationToken); }
        public Task LockEmailAsync(Email email, CancellationToken cancellationToken) => inner.LockEmailAsync(email, cancellationToken);
        public Task AcquireAsync(string providerSubject, Email? email, CancellationToken cancellationToken) => inner.AcquireAsync(providerSubject, email, cancellationToken);
    }
    private sealed class DisabledPlatformInboundSettings : IWhatsAppInboundSettings
    {
        public bool IsEnabled => false;
        public TimeSpan LeaseLifetime => TimeSpan.FromMinutes(2);
        public TimeSpan RetryDelay => TimeSpan.FromSeconds(5);
        public int MaxAttempts => 2;
    }
}
