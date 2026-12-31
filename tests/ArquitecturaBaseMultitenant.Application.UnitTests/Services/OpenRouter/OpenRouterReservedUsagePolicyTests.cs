using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Con la última unidad cubierta solo la operación reservada puede pasar a la toma y solo el ganador puede entregar.</summary>
public sealed class OpenRouterReservedUsagePolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private readonly OpenRouterUsageScope scope;
    private readonly OpenRouterUsageAttempt attempt;
    private readonly OpenRouterUsageReservation held;

    public OpenRouterReservedUsagePolicyTests()
    {
        var actor = new OpenRouterUsageActor(Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(),
            Guid.CreateVersion7(), "web");
        var request = new OpenRouterUsageRequest("test.classify", "test-model", OpenRouterOwner.Platform);
        scope = new(actor, request, true, true, true, new(Guid.CreateVersion7(), null, 1, true),
            new(new(actor.OrganizationId, request.Owner), actor.UserId, 1, true, true));
        var binding = OpenRouterUsagePolicy.Resolve(request, scope).Value;
        attempt = new(Guid.CreateVersion7(), Guid.CreateVersion7(), binding);
        held = new(attempt.OperationId, binding, null, Now.AddMinutes(1), true, true);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Covered_last_unit_is_not_free_balance_for_a_new_operation(bool daily, bool budget)
    {
        var current = scope with { Limits = scope.Limits! with { DailyQuotaAvailable = daily, BudgetAvailable = budget } };
        Assert.Equal(AccessErrors.Wrong, OpenRouterUsagePolicy.Resolve(current.Allowed, current).Error);
        Assert.True(Check(attempt, current, held).IsSuccess);
        Denied(attempt with { OperationId = Guid.CreateVersion7() }, current, held);
        Denied(attempt, current, held, OpenRouterUsagePhase.Delivery);

        var taken = held with { ClaimedAttemptId = attempt.AttemptId };
        Denied(attempt, current, taken);
        Assert.True(Check(attempt, current, taken, OpenRouterUsagePhase.Delivery).IsSuccess);
        Denied(attempt with { AttemptId = Guid.CreateVersion7() }, current, taken, OpenRouterUsagePhase.Delivery);
        Assert.Equal(AccessErrors.Wrong, OpenRouterUsagePolicy.Revalidate(attempt.Binding, current).Error);
    }

    [Fact]
    public void Free_funds_cannot_replace_absent_expired_or_mismatched_evidence()
    {
        Denied(attempt, scope, null);
        Denied(attempt, scope, held with { ExpiresAtUtc = Now });
        Denied(attempt, scope, held with { ExpiresAtUtc = DateTime.SpecifyKind(held.ExpiresAtUtc, DateTimeKind.Unspecified) });
        Denied(attempt, scope, held with { CoversDailyQuota = false });
        Denied(attempt, scope, held with { CoversBudget = false });
        Denied(attempt, scope, held with { Binding = attempt.Binding with { ConnectionVersion = 2 } });
        Denied(attempt with { AttemptId = Guid.Empty }, scope, held);
        Denied(attempt with { OperationId = Guid.Empty }, scope, held with { OperationId = Guid.Empty });
        Denied(attempt, scope, held, OpenRouterUsagePhase.Unspecified);
        Assert.True(Check(attempt, scope, held with { ExpiresAtUtc = Now.AddTicks(1) }).IsSuccess);
    }

    [Fact]
    public void Coverage_never_restores_a_revoked_scope_or_changes_the_consuming_organization()
    {
        var other = Guid.CreateVersion7();
        OpenRouterUsageScope[] denied =
        [
            scope with { OperationAllowed = false },
            scope with { ChannelAllowed = false },
            scope with { OwnerAllowed = false },
            scope with { Actor = scope.Actor with { PeriodId = other } },
            scope with { Actor = scope.Actor with { OrganizationId = other },
                Limits = scope.Limits! with { Account = new(other, OpenRouterOwner.Platform) } },
            scope with { Limits = null },
            scope with { Limits = scope.Limits! with { Version = 2 } },
            scope with { Connection = scope.Connection! with { CanInfer = false } },
            scope with { Connection = scope.Connection! with { Version = 2 } },
        ];
        foreach (var current in denied)
        {
            Denied(attempt, current, held);
            Denied(attempt, current, held with { ClaimedAttemptId = attempt.AttemptId }, OpenRouterUsagePhase.Delivery);
        }
    }

    private static Result Check(OpenRouterUsageAttempt attempt, OpenRouterUsageScope current,
        OpenRouterUsageReservation? reservation, OpenRouterUsagePhase phase = OpenRouterUsagePhase.Dispatch) =>
        OpenRouterReservedUsagePolicy.Revalidate(attempt, phase, current, reservation, Now);

    private static void Denied(OpenRouterUsageAttempt attempt, OpenRouterUsageScope current,
        OpenRouterUsageReservation? reservation, OpenRouterUsagePhase phase = OpenRouterUsagePhase.Dispatch) =>
        Assert.Equal(AccessErrors.Wrong, Check(attempt, current, reservation, phase).Error);
}
