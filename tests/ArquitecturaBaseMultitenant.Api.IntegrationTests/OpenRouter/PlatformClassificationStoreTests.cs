using ArquitecturaBaseMultitenant.Api.IntegrationTests.Support;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.OpenRouter;

/// <summary>Dos hosts sobre el mismo PostgreSQL, con autorización y comprobantes ficticios de Plataforma.</summary>
[Collection(ApiTestGroup.Name)]
public sealed class PlatformClassificationStoreTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static Money Usd(decimal amount) => new(amount, CurrencyCode.Create("USD").Value);

    [Theory]
    [InlineData(1, 1, 2)]
    [InlineData(2, 2, 1)]
    [InlineData(3, 1, 1)]
    public async Task One_platform_balance_between_origins_and_a_single_post_after_revocation(
        int month, int daily, int monthly)
    {
        using var other = factory.WithWebHostBuilder(_ => { });
        var clock = new FakeTimeProvider(new DateTimeOffset(2032, month, 8, 18, 0, 0, TimeSpan.Zero));
        var barrier = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiting = 0;
        Task BothReady()
        {
            if (Interlocked.Increment(ref waiting) == 2) barrier.TrySetResult();
            return barrier.Task.WaitAsync(Ct);
        }

        var a = new Origin(clock, daily, monthly) { FirstRead = BothReady };
        var b = new Origin(clock, daily, monthly) { FirstRead = BothReady };
        await using var first = factory.Services.CreateAsyncScope();
        await using var second = other.Services.CreateAsyncScope();
        var results = await Task.WhenAll(Usage(first, a).ReserveAsync(a.Attempt, Ct),
            Usage(second, b).ReserveAsync(b.Attempt, Ct));
        Assert.Single(results, r => r.IsSuccess);
        var winner = results[0].IsSuccess ? a : b;
        var attempt = winner.Attempt;
        var one = Usage(first, winner);
        var two = Usage(second, winner);
        Assert.True((await two.ReserveAsync(attempt, Ct)).IsSuccess);
        var claims = await Task.WhenAll(one.ClaimAsync(attempt, winner.Connection, Ct),
            two.ClaimAsync(attempt, winner.Connection, Ct));
        Assert.Single(claims, r => r.IsSuccess);
        await CheckAsync(winner, 0, 1, 0, 1);

        winner.Revoked = true;
        winner.Settle(0.75m);
        clock.Advance(TimeSpan.FromDays(32));
        var posted = await Task.WhenAll(one.ReconcileAsync(attempt, Ct), two.ReconcileAsync(attempt, Ct));
        Assert.All(posted, result => Assert.True(result.IsSuccess));
        Assert.True((await one.ReserveAsync(attempt, Ct)).IsFailure);
        await CheckAsync(winner, 0.75m, 0, 0.75m, 0);
    }

    [Fact]
    public async Task Midnight_resets_only_the_day_and_a_new_month_reopens_both_limits()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2032, 5, 30, 23, 59, 59, TimeSpan.Zero));
        await using var scope = factory.Services.CreateAsyncScope();
        var last = new Origin(clock, 1, 2);
        await PostAsync(scope, last);
        var same = new Origin(clock, 1, 2);
        Assert.True((await Usage(scope, same).ReserveAsync(same.Attempt, Ct)).IsFailure);

        clock.Advance(TimeSpan.FromSeconds(1));
        var tomorrow = new Origin(clock, 1, 2);
        await PostAsync(scope, tomorrow);
        await CheckAsync(tomorrow, 1, 0, 2, 0);
        var monthly = new Origin(clock, 3, 2);
        Assert.True((await Usage(scope, monthly).ReserveAsync(monthly.Attempt, Ct)).IsFailure);

        clock.Advance(TimeSpan.FromDays(1));
        var next = new Origin(clock, 1, 2);
        await PostAsync(scope, next);
        await CheckAsync(next, 1, 0, 1, 0);
    }

    [Fact]
    public async Task Revision_rotation_reuse_of_an_attempt_or_receipt_cannot_replace_the_original()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2032, 8, 1, 0, 0, 0, TimeSpan.Zero));
        await using var scope = factory.Services.CreateAsyncScope();
        var first = new Origin(clock, 5, 5);
        var usage = Usage(scope, first);
        Assert.True((await usage.ReserveAsync(first.Attempt, Ct)).IsSuccess);
        var other = new Origin(clock, 5, 5, first.Attempt.AttemptId);
        Assert.True((await Usage(scope, other).ReserveAsync(other.Attempt, Ct)).IsFailure);
        first.Revision++;
        Assert.True((await usage.ClaimAsync(first.Attempt, first.Connection, Ct)).IsFailure);
        first.Revision--;
        var original = first.Connection;
        first.Connection = original with { Version = original.Version + 1 };
        Assert.True((await usage.ClaimAsync(first.Attempt, original, Ct)).IsFailure);
        first.Connection = original;
        await PostAsync(scope, first);

        var second = new Origin(clock, 5, 5);
        var contender = Usage(scope, second);
        Assert.True((await contender.ReserveAsync(second.Attempt, Ct)).IsSuccess);
        Assert.True((await contender.ClaimAsync(second.Attempt, second.Connection, Ct)).IsSuccess);
        second.Settle(1, first.Reference);
        Assert.True((await contender.ReconcileAsync(second.Attempt, Ct)).IsFailure);
        await CheckAsync(second, 1, 1, 1, 1);
    }

    private static async Task PostAsync(AsyncServiceScope scope, Origin origin)
    {
        var usage = Usage(scope, origin);
        Assert.True((await usage.ReserveAsync(origin.Attempt, Ct)).IsSuccess);
        Assert.True((await usage.ClaimAsync(origin.Attempt, origin.Connection, Ct)).IsSuccess);
        origin.Settle(1);
        Assert.True((await usage.ReconcileAsync(origin.Attempt, Ct)).IsSuccess);
    }

    private async Task CheckAsync(Origin origin, decimal spentDay, decimal heldDay, decimal spentMonth, decimal heldMonth)
    {
        await using var check = factory.Services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var row = await db.Set<PlatformClassificationOperation>().AsNoTracking()
            .SingleAsync(o => o.OperationId == origin.Attempt.OperationId, Ct);
        Assert.Equal(origin.Attempt, row.Restore().Attempt);
        var day = row.DayUtc;
        var month = new DateOnly(day.Year, day.Month, 1);
        var periods = db.Set<PlatformClassificationPeriod>().AsNoTracking();
        var daily = await periods.SingleAsync(p => !p.Monthly && p.StartUtc == day, Ct);
        var monthly = await periods.SingleAsync(p => p.Monthly && p.StartUtc == month, Ct);
        Assert.Equal((spentDay, heldDay), (daily.Spent, daily.Held));
        Assert.Equal((spentMonth, heldMonth), (monthly.Spent, monthly.Held));
    }

    private static OpenRouterUsageService Usage(AsyncServiceScope scope, Origin origin)
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var store = new PlatformClassificationStore(db, origin, origin.Clock);
        return new(new PlatformClassificationUsageWriter(store, origin.Clock),
            scope.ServiceProvider.GetRequiredService<IUnitOfWork>(), new(origin.Clock), origin.Clock,
            NullLogger<OpenRouterUsageService>.Instance);
    }

    private sealed class Origin : IPlatformClassificationSource
    {
        private readonly OpenRouterTariffReading tariff;
        private OpenRouterReceiptReading? receipt;
        public Func<Task>? FirstRead { get; set; }
        public FakeTimeProvider Clock { get; }
        public uint Revision { get; set; } = 1;
        public bool Revoked { get; set; }
        public OpenRouterUsageConnection Connection { get; set; } = new(PlatformOpenRouterConnection.SingletonId, null, 7, true);
        public OpenRouterUsageAttempt Attempt { get; }
        public string Reference { get; } = Guid.NewGuid().ToString("N");

        public Origin(FakeTimeProvider clock, int daily, int monthly, Guid? authorization = null)
        {
            Clock = clock;
            var now = clock.GetUtcNow().UtcDateTime;
            var grant = new PlatformClassificationAuthorization(Guid.NewGuid(), Guid.NewGuid(),
                authorization ?? Guid.NewGuid(), Usd(monthly), Usd(daily));
            var binding = new OpenRouterUsageBinding(new(Guid.NewGuid(), Access.Platform, null, null, "test"),
                new(PlatformClassificationAuthorization.Purpose, "test", OpenRouterOwner.Platform, grant),
                new(null, OpenRouterOwner.Platform), Connection.Id, Connection.Version, 5);
            Attempt = new(grant.RequestId, grant.AuthorizationId, binding);
            tariff = new(Attempt.AttemptId, new(Attempt.OperationId, binding, Guid.NewGuid(), Guid.NewGuid(),
                Guid.NewGuid(), Usd(1), now.AddMinutes(2), DateOnly.FromDateTime(now)), now, now.AddDays(1), true);
        }

        public void Settle(decimal amount, string? reference = null) =>
            receipt = new(tariff.Quote, new(Attempt, reference ?? Reference, Usd(amount)), true, true);

        public async Task<PlatformClassificationOrigin?> ReadAsync(Guid organizationId, Guid requestId, CancellationToken ct)
        {
            var binding = Attempt.Binding;
            if (organizationId != binding.Request.Classification!.OrganizationId || requestId != Attempt.OperationId)
                return null;
            if (FirstRead is { } synchronize)
            {
                FirstRead = null;
                await synchronize();
            }
            ct.ThrowIfCancellationRequested();
            if (Revoked) return new(Revision, null, null, true);
            return new(Revision, new(binding.Actor, binding.Request, true, true, true, Connection,
                new(binding.Account, binding.Actor.UserId, binding.LimitsVersion, true, true)), tariff, true);
        }

        public Task<OpenRouterReceiptReading?> FindReceiptAsync(Guid operationId, Guid attemptId, CancellationToken ct) =>
            Task.FromResult(operationId == Attempt.OperationId && attemptId == Attempt.AttemptId ? receipt : null);
    }
}
