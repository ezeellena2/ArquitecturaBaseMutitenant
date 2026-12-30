using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>La decisión de alta, conteo y reapertura se toma con el cupo y la fila del mismo ámbito.</summary>
public sealed class HelpdeskFailurePolicyTests
{
    private static readonly DateTime Midnight = new(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc);
    private readonly Guid first = Guid.CreateVersion7();
    private readonly Guid second = Guid.CreateVersion7();

    [Fact]
    public void New_incidents_are_limited_separately_per_organization_and_utc_day_and_for_platform()
    {
        var full = Quota(first) with { Created = 2 };
        Assert.Equal(HelpdeskFailureAction.QuotaExceeded, Decide(Failure(first), full).Action);
        Assert.Equal(HelpdeskFailureAction.QuotaExceeded, Decide(Failure(first), full with { Created = 0, Limit = 0 }).Action);
        foreach (var scope in new Guid?[] { first, second, null })
        {
            Assert.Equal(new HelpdeskFailureDecision(HelpdeskFailureAction.Create, 1),
                Decide(Failure(scope), Quota(scope) with { Created = 1 }));
        }
        var yesterday = Failure(first) with { OccurredAtUtc = Midnight.AddTicks(-1) };
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(yesterday, Quota(first)).Action);
        Assert.Equal(HelpdeskFailureAction.Create, Decide(yesterday, Quota(first) with
        {
            Day = DateOnly.FromDateTime(Midnight.AddDays(-1)),
        }).Action);
    }

    [Fact]
    public void A_repeat_under_the_cap_or_over_it_reopens_once_per_resolution_and_counts_late_events()
    {
        var failure = Failure(first);
        var quota = Quota(first) with { Created = 2 };
        var open = new HelpdeskFailureIncident(failure.Key, 7, null, null, null);
        Assert.Equal(new HelpdeskFailureDecision(HelpdeskFailureAction.Count, 8), Decide(failure, quota, open));
        var closed = open with { Resolution = Guid.CreateVersion7(), ClosedAtUtc = Midnight.AddTicks(-1) };
        Assert.Equal(new HelpdeskFailureDecision(HelpdeskFailureAction.Reopen, 8, closed.Resolution),
            Decide(failure, quota, closed));
        var recorded = closed with { ReopenedResolution = closed.Resolution, Occurrences = 8 };
        Assert.Equal(new HelpdeskFailureDecision(HelpdeskFailureAction.Count, 9), Decide(failure, quota, recorded));
        var later = recorded with { Resolution = Guid.CreateVersion7(), ClosedAtUtc = Midnight.AddMinutes(1) };
        Assert.Equal(HelpdeskFailureAction.Count, Decide(failure, quota, later).Action);
        Assert.Equal(later.Resolution, Decide(failure with { OccurredAtUtc = Midnight.AddMinutes(2) }, quota, later).ReopenResolution);
    }

    [Fact]
    public void A_mismatched_scope_or_fingerprint_cannot_create_count_or_consume_quota()
    {
        var failure = Failure(first);
        var existing = new HelpdeskFailureIncident(failure.Key, 1, null, null, null);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(failure, Quota(second)).Action);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(failure, Quota(null)).Action);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(Failure(second), Quota(second), existing).Action);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(Failure(null), Quota(null), existing).Action);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(failure, Quota(first),
            existing with { Key = new(first, "other") }).Action);
        Assert.Equal(HelpdeskFailureAction.Reject, Decide(Failure(Guid.Empty), Quota(Guid.Empty)).Action);
    }

    private static HelpdeskFailure Failure(Guid? scope) => new(new(scope, "same"), Midnight, "source", 4, null, null);
    private static HelpdeskFailureQuota Quota(Guid? scope) => new(scope, DateOnly.FromDateTime(Midnight), 0, 2);

    private static HelpdeskFailureDecision Decide(HelpdeskFailure failure, HelpdeskFailureQuota quota,
        HelpdeskFailureIncident? existing = null) => HelpdeskFailurePolicy.Decide(failure, quota, existing);
}
