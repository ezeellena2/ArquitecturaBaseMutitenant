using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>La lectura de autorización y la conexión que se abrió pueden diferir aun dentro del mismo intento.</summary>
public sealed class OpenRouterConnectionResolverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider clock = new();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dispatch_keeps_the_opened_instance_instead_of_the_equal_reference_from_the_scope(bool platform)
    {
        var (attempt, scope, reservation) = Arrange(platform);
        var opened = scope.Connection! with { };
        Assert.NotSame(scope.Connection, opened);
        var resolved = Resolve(attempt, scope, reservation, opened, Ct);
        Assert.Same(opened, resolved.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_valid_reservation_never_authorizes_a_different_or_revoked_connection(bool platform)
    {
        var (attempt, scope, reservation) = Arrange(platform);
        var selected = Assert.IsType<OpenRouterUsageConnection>(scope.Connection);
        foreach (var opened in new OpenRouterUsageConnection?[]
        {
            null,
            selected with { CanInfer = false },
            selected with { Id = Guid.CreateVersion7() },
            selected with { Version = selected.Version + 1 },
            selected with { OrganizationId = Guid.CreateVersion7() },
            selected with { OrganizationId = platform ? scope.Actor.OrganizationId : null },
        })
        {
            var result = Resolve(attempt, scope, reservation, opened, Ct);
            Assert.Equal(AccessErrors.Wrong, result.Error);
            Assert.Throws<InvalidOperationException>(() => result.Value);
        }
    }

    [Fact]
    public void Opening_the_original_connection_does_not_override_a_new_scope_or_a_claimed_reservation()
    {
        var (attempt, scope, reservation) = Arrange(false);
        var opened = scope.Connection! with { };
        var changed = scope with { Connection = opened with { Version = opened.Version + 1 } };
        Assert.Equal(AccessErrors.Wrong, Resolve(attempt, changed, reservation, opened, Ct).Error);
        Assert.Equal(AccessErrors.Wrong, Resolve(attempt, changed, reservation, changed.Connection, Ct).Error);
        Assert.Equal(AccessErrors.Wrong, Resolve(attempt, scope with { OperationAllowed = false }, reservation, opened, Ct).Error);
        var taken = reservation with { ClaimedAttemptId = attempt.AttemptId };
        Assert.Equal(AccessErrors.Wrong, Resolve(attempt, scope, taken, opened, Ct).Error);
    }

    [Fact]
    public void Cancellation_and_expiry_at_opening_block_the_previous_authorization()
    {
        var (attempt, scope, reservation) = Arrange(false);
        Assert.Throws<OperationCanceledException>(() =>
            Resolve(attempt, scope, reservation, scope.Connection, new CancellationToken(true)));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(AccessErrors.Wrong, Resolve(attempt, scope, reservation, scope.Connection, Ct).Error);
    }

    private (OpenRouterUsageAttempt, OpenRouterUsageScope, OpenRouterUsageReservation) Arrange(bool platform)
    {
        var owner = platform ? OpenRouterOwner.Platform : OpenRouterOwner.Organization;
        var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(),
            Guid.CreateVersion7(), "web");
        var request = new OpenRouterUsageRequest("test.helpdesk.classification", "test-model", owner);
        var scope = new OpenRouterUsageScope(actor, request, true, true, true,
            new(Guid.CreateVersion7(), platform ? null : actor.OrganizationId, 7, true),
            new(new(actor.OrganizationId, owner), actor.UserId, 2, true, true));
        var binding = OpenRouterUsagePolicy.Resolve(request, scope).Value;
        var attempt = new OpenRouterUsageAttempt(Guid.CreateVersion7(), Guid.CreateVersion7(), binding);
        var reservation = new OpenRouterUsageReservation(attempt.OperationId, binding, null,
            clock.GetUtcNow().UtcDateTime.AddMinutes(1), true, true);
        return (attempt, scope, reservation);
    }

    private Result<OpenRouterUsageConnection> Resolve(OpenRouterUsageAttempt attempt, OpenRouterUsageScope scope,
        OpenRouterUsageReservation reservation, OpenRouterUsageConnection? opened, CancellationToken ct) =>
        new OpenRouterConnectionResolver(clock).Resolve(attempt, scope, reservation, opened, ct);
}
