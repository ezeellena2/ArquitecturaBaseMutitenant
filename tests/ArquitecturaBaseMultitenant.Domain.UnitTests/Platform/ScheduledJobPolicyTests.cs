using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Platform;

/// <summary>Una pausa no se alarga editándola y al terminar no recupera los turnos que pasaron.</summary>
public sealed class ScheduledJobPolicyTests
{
    private static readonly DateTime Now = new(2027, 1, 4, 12, 0, 0, DateTimeKind.Utc);
    private static readonly ScheduledJobTimetable Daily = new([], new TimeOnly(3, 0), "UTC");

    [Fact]
    public void Editing_a_running_pause_keeps_its_original_seven_day_limit()
    {
        var policy = ScheduledJobPolicy.For("idempotency.cleanup");
        Assert.False(policy.CanPauseUntil(Now.AddDays(7).AddSeconds(1), Now));
        policy.Change(ScheduledJobMode.Paused, Daily, Now.AddDays(6), Now);

        var later = Now.AddDays(2);
        Assert.True(policy.CanPauseUntil(Now.AddDays(7), later));
        Assert.False(policy.CanPauseUntil(later.AddDays(7), later));
        Assert.Throws<ArgumentException>(() => policy.Change(ScheduledJobMode.Paused, Daily, later.AddDays(7), later));
        Assert.Equal(2, policy.Revision);

        // Terminada, otra pausa empieza de cero.
        Assert.True(policy.CanPauseUntil(Now.AddDays(13), Now.AddDays(6)));
    }

    [Fact]
    public void Only_turns_after_the_change_the_last_run_and_the_pause_are_due()
    {
        var policy = ScheduledJobPolicy.For("idempotency.cleanup");
        policy.Change(ScheduledJobMode.Automatic, Daily, null, Now);
        Assert.Equal(Now, policy.DueSince(null));
        Assert.Equal(Now, policy.DueSince(Now.AddDays(-3)));
        Assert.Equal(Now.AddDays(1), policy.DueSince(Now.AddDays(1)));

        policy.Change(ScheduledJobMode.Paused, Daily, Now.AddDays(3), Now);
        Assert.True(policy.IsStoppedAt(Now.AddDays(2)));
        Assert.False(policy.IsStoppedAt(Now.AddDays(3)));
        Assert.Equal(Now.AddDays(3).AddTicks(-1), policy.DueSince(Now.AddDays(-1)));
    }

    [Fact]
    public void A_request_is_closed_once_and_a_later_begin_is_rejected()
    {
        var run = ScheduledJobRun.Request(7, "rate-limit.counter-cleanup", Guid.NewGuid(), Now);
        run.Discard(JobRunReason.RequestExpired, Now.AddMinutes(11));
        run.Discard(JobRunReason.TurnedOff, Now.AddMinutes(12));
        Assert.Equal((JobRunOutcome.Skipped, JobRunReason.RequestExpired), (run.Outcome, run.Reason));
        Assert.Throws<InvalidOperationException>(() => run.Begin(Now.AddMinutes(13)));
    }
}
