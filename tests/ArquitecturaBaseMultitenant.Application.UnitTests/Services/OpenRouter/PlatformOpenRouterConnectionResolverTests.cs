using System.Security.Cryptography;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>La operación de Soporte debe poder abrir la conexión exacta sin una cuenta del Asistente ni un envío.</summary>
public sealed class PlatformOpenRouterConnectionResolverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Opens_the_singleton_once_for_the_original_account_and_returns_only_the_reference(bool business)
    {
        var f = new Fixture(business);
        var opened = (await f.Resolver.OpenAsync(f.Attempt, Ct)).Value;

        Assert.Equal(f.Scope.Connection, opened);
        Assert.NotSame(f.Scope.Connection, opened);
        Assert.Equal(PlatformOpenRouterConnection.SingletonId, opened.Id);
        Assert.NotEqual(PlatformOpenRouterConnection.ProtectionScope, opened.Id);
        Assert.Equal(1, f.RepositoryReads);
        Assert.Equal(1, f.Openings);
        Assert.Equal(3, f.Authorizations);
        Assert.Equal(nameof(OpenRouterUsageConnection), opened.ToString());
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("organization")]
    [InlineData("inference")]
    [InlineData("taken")]
    public async Task Refuses_unrelated_or_unauthorized_operations_before_reading_credentials(string reason)
    {
        var f = new Fixture(true, reason == "organization", reason == "foreign");
        if (reason == "inference")
            f.Scope = f.Scope with { Connection = f.Scope.Connection! with { CanInfer = false } };
        if (reason == "taken")
            f.Reservation = f.Reservation with { ClaimedAttemptId = Guid.CreateVersion7() };

        Assert.Equal(AccessErrors.Wrong, (await f.Resolver.OpenAsync(f.Attempt, Ct)).Error);
        Assert.Equal(0, f.RepositoryReads);
        Assert.Equal(0, f.Openings);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("rotated")]
    [InlineData("unreadable")]
    [InlineData("invalid")]
    public async Task Cannot_substitute_a_connection_even_if_the_usage_source_still_authorizes_it(string reason)
    {
        var f = new Fixture();
        if (reason == "missing") f.Row = null;
        if (reason == "rotated") f.Version++;
        if (reason == "unreadable") f.Key = null;
        if (reason == "invalid") f.Key = "invalid key";

        Assert.Equal(AccessErrors.Wrong, (await f.Resolver.OpenAsync(f.Attempt, Ct)).Error);
        Assert.Equal(1, f.RepositoryReads);
        Assert.Equal(reason is "invalid" or "unreadable" ? 1 : 0, f.Openings);
    }

    [Fact]
    public async Task Revoking_inference_while_reading_the_row_blocks_even_the_local_opening()
    {
        var f = new Fixture();
        f.DuringRepositoryRead = () => f.Scope = f.Scope with { Connection = f.Scope.Connection! with { CanInfer = false } };

        Assert.Equal(AccessErrors.Wrong, (await f.Resolver.OpenAsync(f.Attempt, Ct)).Error);
        Assert.Equal(0, f.Openings);
        Assert.Equal(1, f.RepositoryReads);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("taken")]
    [InlineData("rotated")]
    [InlineData("period")]
    [InlineData("expired")]
    public async Task Rechecks_the_original_attempt_after_opening(string change)
    {
        var f = new Fixture(true);
        f.DuringOpen = () =>
        {
            if (change == "permission") f.Scope = f.Scope with { OperationAllowed = false };
            if (change == "taken") f.Reservation = f.Reservation with { ClaimedAttemptId = f.Attempt.AttemptId };
            if (change == "rotated") f.Scope = f.Scope with { Connection = f.Scope.Connection! with { Version = 8 } };
            if (change == "period") f.Scope = f.Scope with { Actor = f.Scope.Actor with { PeriodId = Guid.CreateVersion7() } };
            if (change == "expired") f.Clock.Advance(TimeSpan.FromMinutes(1));
        };

        Assert.Equal(AccessErrors.Wrong, (await f.Resolver.OpenAsync(f.Attempt, Ct)).Error);
        Assert.Equal(1, f.Openings);
        Assert.Equal(1, f.RepositoryReads);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_during_a_completed_read_prevents_opening_or_returning_the_reference(bool final)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var f = new Fixture();
        if (final) f.DuringFinalRead = stop.Cancel;
        else f.DuringRepositoryRead = stop.Cancel;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Resolver.OpenAsync(f.Attempt, stop.Token));
        Assert.Equal(final ? 1 : 0, f.Openings);
    }

    internal sealed class Fixture : IOpenRouterConnectionRepository, IOpenRouterReservedUsageSource, IPayloadProtector
    {
        internal FakeTimeProvider Clock { get; } = new();
        internal PlatformOpenRouterConnectionResolver Resolver { get; }
        internal OpenRouterUsageAttempt Attempt { get; }
        internal OpenRouterUsageScope Scope { get; set; }
        internal OpenRouterUsageReservation Reservation { get; set; }
        internal PlatformOpenRouterConnection? Row { get; set; }
        internal uint Version { get; set; } = 7;
        internal string? Key { get; set; } = "test-only";
        internal int RepositoryReads { get; private set; }
        internal int Openings { get; private set; }
        internal int Authorizations { get; private set; }
        internal Action? DuringOpen { get; set; }
        internal Action? DuringRepositoryRead { get; set; }
        internal Action? DuringFinalRead { get; set; }

        internal Fixture(bool business = false, bool own = false, bool foreign = false)
        {
            var now = Clock.GetUtcNow().UtcDateTime;
            var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), business ? Access.Business : Access.Platform,
                business ? Guid.CreateVersion7() : null, business ? Guid.CreateVersion7() : null, "web");
            var request = new OpenRouterUsageRequest("test.helpdesk.classification", "test-model",
                own ? OpenRouterOwner.Organization : OpenRouterOwner.Platform);
            var id = foreign ? Guid.CreateVersion7() : PlatformOpenRouterConnection.SingletonId;
            Scope = new(actor, request, true, true, true, new(id, own ? actor.OrganizationId : null, Version, true),
                new(new(actor.OrganizationId, request.Owner), actor.UserId, 3, true, true));
            Attempt = new(Guid.CreateVersion7(), Guid.CreateVersion7(), OpenRouterUsagePolicy.Resolve(request, Scope).Value);
            Reservation = new(Attempt.OperationId, Attempt.Binding, null, now.AddMinutes(1), true, true);
            Row = new("sealed-test", Guid.CreateVersion7(), now, now, true);
            Resolver = new(this, this, this, new(Clock));
        }

        public Task<(OpenRouterUsageScope? Current, OpenRouterUsageReservation? Reservation)> ReadAsync(
            OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase, CancellationToken ct)
        {
            Assert.Equal(Attempt, attempt);
            Assert.Equal(OpenRouterUsagePhase.Dispatch, phase);
            if (++Authorizations == 3) DuringFinalRead?.Invoke();
            return Task.FromResult<(OpenRouterUsageScope?, OpenRouterUsageReservation?)>((Scope, Reservation));
        }

        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> ReadAsync(CancellationToken ct)
        {
            RepositoryReads++;
            DuringRepositoryRead?.Invoke();
            return Task.FromResult((Version, Row));
        }

        public string Unprotect(string protectedPayload, Guid scopeId)
        {
            Assert.Equal(PlatformOpenRouterConnection.ProtectionScope, scopeId);
            Assert.Equal("sealed-test", protectedPayload);
            Openings++;
            DuringOpen?.Invoke();
            return Key ?? throw new CryptographicException();
        }

        public string Protect(string payload) => throw new NotSupportedException();
        public string Unprotect(string protectedPayload) => throw new NotSupportedException();
        public Task<(uint Version, PlatformOpenRouterConnection? Connection)> LockAsync(CancellationToken ct) =>
            throw new NotSupportedException();
        public void Set(PlatformOpenRouterConnection connection) => throw new NotSupportedException();
    }
}
