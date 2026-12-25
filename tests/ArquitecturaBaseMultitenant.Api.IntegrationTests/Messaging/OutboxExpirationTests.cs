using System.Collections.Concurrent;
using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Configuration.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Invitations;
using ArquitecturaBaseMultitenant.Application.Models.Messaging;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Infrastructure.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Messaging;

/// <summary>
/// KAN-471: el vencimiento corre en bloque fuera de las 25 lecturas de <c>ClaimNextAsync</c>, deja las filas en
/// <see cref="OutboxStatus.Failed"/> con <see cref="OutboxMessage.ExpiredCode"/> y corre <c>RecordExpiredAsync</c> en
/// una transacción propia para que un fallo del observador no revierta el reclamo ni trabe la entrega.
/// </summary>
[Collection(ApiTestGroup.Name)]
public sealed partial class OutboxExpirationTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task One_hundred_expired_messages_ahead_of_one_valid_message_expire_to_failed_and_deliver_the_valid_one_in_one_pass()
    {
        const int expiredCount = 100;
        var channel = $"exp-batch-{Guid.NewGuid():N}"[..36];
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var delivered = new ConcurrentBag<string>();

        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => new RecordingSender(channel, delivered));
            }));
        using var _ = host.CreateClient();

        var expiredIds = new List<Guid>(expiredCount);
        Guid validId = Guid.Empty;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                for (var index = 0; index < expiredCount; index++)
                {
                    expiredIds.Add(outbox.Enqueue(
                        channel,
                        $"expired-{index:D3}",
                        options: new OutboxEnqueueOptions(
                            Priority: OutboxPriority.Reply,
                            DiscardAfterUtc: nowUtc.AddMinutes(5))));
                }

                validId = outbox.Enqueue(
                    channel,
                    "valid-payload",
                    options: new OutboxEnqueueOptions(
                        Priority: OutboxPriority.Notice,
                        DiscardAfterUtc: nowUtc.AddMinutes(30)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        clock.Advance(TimeSpan.FromMinutes(10));

        var drain = new OutboxDrain(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            Options.Create(new OutboxOptions { BatchSize = 25, DrainInBackground = true }),
            []);
        await drain.DrainAsync(Ct);

        Assert.Equal(["valid-payload"], delivered.ToArray());

        await using var verifyScope = host.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expiredRows = await db.OutboxMessages.AsNoTracking()
            .Where(row => expiredIds.Contains(row.Id))
            .ToArrayAsync(Ct);
        Assert.Equal(expiredCount, expiredRows.Length);
        Assert.All(expiredRows, row =>
        {
            Assert.Equal(OutboxStatus.Failed, row.Status);
            Assert.Equal(OutboxMessage.ExpiredCode, row.LastErrorCode);
            Assert.Null(row.NextAttemptAtUtc);
            Assert.Empty(row.EncryptedPayload);
            // El vencimiento en bloque va por SQL: anota el cierre igual que el dominio.
            Assert.Equal(clock.GetUtcNow().UtcDateTime, row.ClosedAtUtc);
            Assert.Equal(InvitationDeliveryStatus.Failed, InvitationDeliveryProjection.FromOutbox(row.Status));
        });

        var validRow = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == validId, Ct);
        Assert.Equal(OutboxStatus.Sent, validRow.Status);
        Assert.Null(validRow.NextAttemptAtUtc);
        Assert.Empty(validRow.EncryptedPayload);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Observer_failure_on_expired_messages_neither_reverts_expiration_nor_blocks_valid_delivery(bool expirationExceedsCutoff)
    {
        var channel = $"exp-obs-{Guid.NewGuid():N}"[..36];
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        var delivered = new ConcurrentBag<string>();
        var observer = new ThrowingExpiredObserver(channel, expirationExceedsCutoff ? clock : null);

        await using var host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(clock);
                services.RemoveAll<IChannelSender>();
                services.AddScoped<IChannelSender>(_ => new RecordingSender(channel, delivered));
                services.AddScoped<IOutboxDeliveryObserver>(_ => observer);
            }));
        using var _ = host.CreateClient();

        Guid expiredId = Guid.Empty;
        Guid validId = Guid.Empty;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var outbox = scope.ServiceProvider.GetRequiredService<IOutbox>();
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().ExecuteInTransactionAsync(_ =>
            {
                expiredId = outbox.Enqueue(
                    channel,
                    "expired-payload",
                    options: new OutboxEnqueueOptions(
                        Priority: OutboxPriority.Reply,
                        DiscardAfterUtc: nowUtc.AddMinutes(2)));
                validId = outbox.Enqueue(
                    channel,
                    "valid-after-throw",
                    options: new OutboxEnqueueOptions(
                        Priority: OutboxPriority.Notice,
                        DiscardAfterUtc: nowUtc.AddMinutes(30)));
                return Task.FromResult(Result.Success());
            }, CommitPolicy.OnSuccess, Ct);
        }

        clock.Advance(TimeSpan.FromMinutes(5));

        var drain = new OutboxDrain(
            host.Services.GetRequiredService<IServiceScopeFactory>(),
            clock,
            Options.Create(new OutboxOptions { BatchSize = 25, DrainInBackground = true }),
            []);
        await drain.DrainWithCutoffAsync(expirationExceedsCutoff ? TimeSpan.FromSeconds(1) : null, Ct);

        Assert.Equal(1, observer.ExpiredCalls);
        Assert.Equal(["valid-after-throw"], delivered.ToArray());

        await using var verifyScope = host.Services.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var expiredRow = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == expiredId, Ct);
        Assert.Equal(OutboxStatus.Failed, expiredRow.Status);
        Assert.Equal(OutboxMessage.ExpiredCode, expiredRow.LastErrorCode);
        Assert.Null(expiredRow.NextAttemptAtUtc);
        Assert.Empty(expiredRow.EncryptedPayload);

        var validRow = await db.OutboxMessages.AsNoTracking().SingleAsync(row => row.Id == validId, Ct);
        Assert.Equal(OutboxStatus.Sent, validRow.Status);
    }

    private sealed class ThrowingExpiredObserver(string key, FakeTimeProvider? clock) : IOutboxDeliveryObserver
    {
        private int _expiredCalls;

        public string Key => key;

        public int ExpiredCalls => _expiredCalls;

        public Task RecordAcceptedAsync(Guid messageId, OutboxDeliveryReceipt receipt, DateTime acceptedAtUtc, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task RecordExpiredAsync(Guid messageId, DateTime expiredAtUtc, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _expiredCalls);
            clock?.Advance(TimeSpan.FromSeconds(2));
            throw new InvalidOperationException("Simulated observer failure during RecordExpiredAsync.");
        }
    }

    private sealed class RecordingSender(string key, ConcurrentBag<string> sink) : IChannelSender
    {
        public string Key => key;

        public Task SendAsync(string payload, CancellationToken cancellationToken)
        {
            sink.Add(payload);
            return Task.CompletedTask;
        }
    }
}
