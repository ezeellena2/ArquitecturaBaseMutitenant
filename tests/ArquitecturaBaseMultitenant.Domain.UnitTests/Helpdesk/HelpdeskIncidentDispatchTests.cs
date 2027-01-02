using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>El orden de recepción de la confirmación no altera el episodio al que pertenece la falla.</summary>
public sealed class HelpdeskIncidentDispatchTests
{
    private static readonly DateTime Start = DateTime.UnixEpoch;

    [Theory]
    [InlineData(1, HelpdeskRequestStatus.Resolved)]
    [InlineData(2, HelpdeskRequestStatus.Resolved)]
    [InlineData(3, HelpdeskRequestStatus.InProgress)]
    public void Late_closure_uses_occurrence_not_receipt(int minute, HelpdeskRequestStatus expected)
    {
        var row = Create();
        row.Repeat(Start.AddMinutes(minute), Start.AddMinutes(4), null);
        row.Repeat(Start, Start.AddMinutes(5), null);
        var id = Guid.CreateVersion7();
        row.Resolve(id, Start.AddMinutes(2));
        Assert.Equal(expected, row.Status);
        Assert.Equal(Start.AddMinutes(5), row.LastChangedAtUtc);
        Assert.Equal(id, row.Resolution);
    }

    [Fact]
    public void Expired_attempt_cannot_acknowledge_the_new_owner_or_duplicate_a_comment()
    {
        var row = Create();
        var episode = Guid.CreateVersion7();
        var now = Start.AddMinutes(3);
        var lease = TimeSpan.FromSeconds(10);
        row.Repeat(now, now, null);
        Assert.True(row.Claim(now, lease));
        var first = row.AttemptId!.Value;
        Assert.False(row.Claim(now, lease));
        Assert.True(row.Observe(first, "123", episode, Start.AddMinutes(1), now));
        var message = row.PendingMessageId!.Value;
        Assert.True(row.BeginComment(first, message, now));
        Assert.False(row.BeginComment(first, message, now));
        now += lease;
        Assert.True(row.Claim(now, lease));
        var second = row.AttemptId!.Value;
        row.Finish(first, message, true, now);
        Assert.True(row.Holds(second, now));
        Assert.False(row.Observe(second, "321", null, null, now));
        Assert.True(row.Observe(second, "123", null, null, now));
        Assert.False(row.BeginComment(second, message, now));
        Assert.Equal(message, row.PendingMessageId);
        row.Finish(second, message, true, now);
        Assert.Null(row.PendingMessageId);
        Assert.Null(row.CommentStartedAtUtc);
        Assert.Null(row.UnverifiedSinceUtc);
    }

    [Fact]
    public void A_reported_change_asks_for_one_reading_and_is_not_lost_while_another_is_in_progress()
    {
        var row = Create();
        var now = Start.AddMinutes(5);
        Assert.False(row.RequireReading(now, now));
        Assert.True(row.Claim(now, TimeSpan.FromMinutes(1)));
        Assert.True(row.Observe(row.AttemptId!.Value, "123", null, null, now));
        Assert.Null(row.UnverifiedSinceUtc);
        Assert.True(row.RequireReading(now, now));
        Assert.NotNull(row.UnverifiedSinceUtc);
        Assert.False(row.RequireReading(now, now));

        Assert.True(row.Claim(now, TimeSpan.FromMinutes(1)));
        Assert.False(row.RequireReading(now.AddSeconds(1), now));
        Assert.True(row.Observe(row.AttemptId!.Value, "123", null, null, now));
        Assert.Null(row.UnverifiedSinceUtc);
        Assert.True(row.RequireReading(now.AddSeconds(1), now));
    }

    [Fact]
    public void Next_episode_supersedes_an_old_message_and_an_older_read_cannot_restore_it()
    {
        var row = Create();
        var now = Start.AddMinutes(5);
        row.Repeat(now, now, null);
        Assert.True(row.Claim(now, TimeSpan.FromMinutes(1)));
        var attempt = row.AttemptId!.Value;
        var first = Guid.CreateVersion7();
        var second = Guid.CreateVersion7();
        Assert.True(row.Observe(attempt, "123", first, Start.AddMinutes(1), now));
        var previous = row.PendingMessageId!.Value;
        Assert.True(row.Observe(attempt, "123", second, Start.AddMinutes(4), now));
        Assert.NotEqual(previous, row.PendingMessageId);
        Assert.False(row.BeginComment(attempt, previous, now));
        Assert.False(row.Observe(attempt, "123", first, Start.AddMinutes(1), now));
        Assert.Equal(second, row.ReopenedResolution);
    }

    [Fact]
    public void Uncertain_global_creation_is_discovered_without_a_second_creation()
    {
        var row = HelpdeskIncident.Create(null, "same", Start, Start, "source", 5, null);
        Assert.True(row.Claim(Start, TimeSpan.FromMinutes(1)));
        Assert.True(row.BeginCreate(row.AttemptId!.Value, Start));
        row.Finish(row.AttemptId.Value, null, false, Start);
        Assert.True(row.Claim(Start, TimeSpan.FromMinutes(1)));
        Assert.False(row.BeginCreate(row.AttemptId!.Value, Start));
        Assert.True(row.Observe(row.AttemptId.Value, "123", null, null, Start));
        Assert.Equal("123", row.JiraId);
        Assert.False(row.SummaryPending);
    }

    private static HelpdeskIncident Create() =>
        HelpdeskIncident.Create(Guid.CreateVersion7(), "same", Start, Start, "source", 5, "Exception");
}
