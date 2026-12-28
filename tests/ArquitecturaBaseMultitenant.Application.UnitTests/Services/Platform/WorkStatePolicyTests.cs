using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Domain.Platform;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Platform;

/// <summary>Los dos paneles ordenan con las mismas prioridades y evalúan los límites con la misma hora UTC.</summary>
public sealed class WorkStatePolicyTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 25, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Attention_orders_visible_effects_first_then_severity_and_requires_more_than_one_hour()
    {
        var hour = NowUtc.AddHours(-1);
        Assert.Null(WorkStatePolicy.Priority(WorkState.Running, hour, NowUtc));
        Assert.Null(WorkStatePolicy.Priority(WorkState.Retrying, hour, NowUtc));
        Assert.Null(WorkStatePolicy.Priority(WorkState.Skipped, hour, NowUtc, reason: JobRunReason.AlreadyRunning));
        Assert.Null(WorkStatePolicy.Priority(WorkState.NoData, hour, NowUtc));
        var old = hour.AddTicks(-1);
        int?[] priorities =
        [
            WorkStatePolicy.Priority(WorkState.Retrying, old, NowUtc, noticed: true),
            WorkStatePolicy.Priority(WorkState.Review, old, NowUtc),
            WorkStatePolicy.Priority(WorkState.Failed, old, NowUtc),
            WorkStatePolicy.Priority(WorkState.Late, old, NowUtc),
            WorkStatePolicy.Priority(WorkState.Partial, old, NowUtc),
            WorkStatePolicy.Priority(WorkState.Skipped, old, NowUtc, reason: JobRunReason.KeyRingMismatch),
            WorkStatePolicy.Priority(WorkState.Running, old, NowUtc)
        ];
        Assert.All(priorities, priority => Assert.NotNull(priority));
        Assert.Equal(priorities.Length, priorities.Distinct().Count());
        Assert.Equal(priorities.Order(), priorities);
    }

    [Fact]
    public void Queued_jobs_are_late_at_ten_minutes_and_a_missed_schedule_after_ten_minutes()
    {
        var boundary = NowUtc.AddMinutes(-10);
        var job = new ScheduledJobCalendarRow("job.test", null, null, boundary, null, null, false);
        Assert.False(WorkStatePolicy.IsLate(job, NowUtc));
        Assert.True(WorkStatePolicy.IsLate(job, NowUtc.AddTicks(1)));
        var enqueued = job with { NextRunAtUtc = NowUtc.AddDays(1), WaitingSinceUtc = boundary };
        Assert.False(WorkStatePolicy.IsLate(enqueued, NowUtc.AddTicks(-1)));
        Assert.True(WorkStatePolicy.IsLate(enqueued, NowUtc));
    }
}
