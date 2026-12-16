using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppBroadcastWindowTests
{
    private static readonly DateTime Start = new(2026, 12, 16, 16, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan Validity = TimeSpan.FromHours(4);

    [Fact]
    public void The_window_includes_the_start_excludes_the_end_and_only_gets_shorter()
    {
        var campaign = Campaign(Start);
        var chosen = Start.AddHours(3);
        Assert.True(campaign.ConfigureWindow(Start, chosen, Validity).IsSuccess);
        Assert.Equal(1, campaign.ScheduleRevision);
        Assert.Equal(chosen, campaign.EffectiveSendUntilUtc);
        Assert.False(campaign.IsDue(Start.AddTicks(-1)));
        Assert.True(campaign.IsDue(Start));
        Assert.False(campaign.IsDue(chosen));
        Assert.False(campaign.IsWindowExpired(chosen.AddTicks(-1), Validity));
        Assert.True(campaign.IsWindowExpired(chosen, Validity));
        campaign.TightenWindow(TimeSpan.FromHours(1));
        campaign.TightenWindow(Validity);
        Assert.Equal(chosen, campaign.SendUntilUtc);
        Assert.Equal(Start.AddHours(1), campaign.EffectiveSendUntilUtc);
        Assert.False(campaign.IsDue(Start.AddHours(1)));
        Assert.True(campaign.ConfigureWindow(Start, null, Validity).IsFailure);
    }

    [Fact]
    public void Invalid_input_never_truncates_or_installs_a_window()
    {
        var campaign = Campaign(null);
        var unspecified = DateTime.SpecifyKind(Start, DateTimeKind.Unspecified);
        Assert.True(campaign.ConfigureWindow(unspecified, null, Validity).IsFailure);
        Assert.True(campaign.ConfigureWindow(Start, unspecified.AddMinutes(1), Validity).IsFailure);
        Assert.True(campaign.ConfigureWindow(Start, Start, Validity).IsFailure);
        Assert.True(campaign.ConfigureWindow(Start, Start.AddTicks(-1), Validity).IsFailure);
        Assert.True(campaign.ConfigureWindow(Start, Start.Add(Validity).AddTicks(1), Validity).IsFailure);
        Assert.True(campaign.ConfigureWindow(Start, null, TimeSpan.Zero).IsFailure);
        Assert.True(campaign.ConfigureWindow(DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc), null, Validity).IsFailure);
        Assert.Null(campaign.WindowStartUtc);
        Assert.Equal(0, campaign.ScheduleRevision);
        Assert.True(campaign.ConfigureWindow(Start, Start.Add(Validity), Validity).IsSuccess);
    }

    [Fact]
    public void A_legacy_schedule_uses_the_original_time_and_never_restarts_its_clock_at_boot()
    {
        var campaign = Campaign(Start);
        var back = Start.AddDays(1);
        Assert.True(campaign.IsWindowExpired(back, Validity));
        campaign.TightenWindow(Validity);
        Assert.Equal(Start, campaign.WindowStartUtc);
        Assert.Equal(Start.Add(Validity), campaign.EffectiveSendUntilUtc);
        Assert.Equal(0, campaign.ScheduleRevision);
        campaign.ExpireWindow(back);
        Assert.Equal(WhatsAppBroadcastStatus.Paused, campaign.Status);
        Assert.Null(campaign.StartedAtUtc);
        var unknown = Campaign(null);
        Assert.Null(unknown.EffectiveDeadlineUtc(Validity));
        Assert.True(unknown.IsWindowExpired(back, Validity));
    }

    [Fact]
    public void Only_explicit_rescheduling_opens_a_new_revision_and_an_old_timer_cannot_close_it()
    {
        var campaign = Campaign(null);
        Assert.True(campaign.ConfigureWindow(Start, null, Validity).IsSuccess);
        campaign.Start(Start);
        campaign.MarkWindowFull();
        Assert.False(campaign.IsDue(Start.AddHours(1)));
        campaign.ClearWindowFull();
        Assert.True(campaign.IsDue(Start.AddHours(1)));
        campaign.MarkWindowFull();
        var channel = Guid.NewGuid();
        campaign.Pause(channel, WhatsAppBroadcastPauseReason.ChannelRestricted, Start.AddMinutes(5));
        var end = Start.Add(Validity);
        Assert.True(campaign.Resume(end, Validity).IsFailure);
        campaign.ExpireWindow(end);
        Assert.Equal(WhatsAppBroadcastPauseReason.WindowExpired, campaign.PausedReason);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelRestricted, campaign.PausedChannelReason);
        Assert.Equal(channel, campaign.PausedChannelId);
        Assert.True(campaign.Resume().IsFailure);
        var tomorrow = Start.AddDays(1);
        Assert.True(campaign.Reschedule(tomorrow, tomorrow, Validity).IsFailure);
        Assert.Equal(1, campaign.ScheduleRevision);
        Assert.True(campaign.Reschedule(tomorrow, null, Validity).IsSuccess);
        Assert.Equal(2, campaign.ScheduleRevision);
        Assert.False(campaign.WindowFull);
        Assert.Null(campaign.PausedAtUtc);
        Assert.Null(campaign.StartedAtUtc);
        Assert.Equal(tomorrow.Add(Validity), campaign.EffectiveSendUntilUtc);
        campaign.ExpireWindow(end);
        Assert.Equal(WhatsAppBroadcastStatus.Scheduled, campaign.Status);
        Assert.False(campaign.IsDue(end));
        Assert.True(campaign.IsDue(tomorrow));
        Assert.True(campaign.Cancel().IsSuccess);
        campaign.ExpireWindow(tomorrow.Add(Validity));
        campaign.FinishAfterSettlement(tomorrow.Add(Validity));
        Assert.Equal(WhatsAppBroadcastStatus.Cancelled, campaign.Status);
    }

    [Fact]
    public void Acceptance_after_the_deadline_preserves_the_result_and_never_requeues_the_recipient()
    {
        var campaign = Campaign(Start);
        Assert.True(campaign.ConfigureWindow(Start, null, Validity).IsSuccess);
        var recipient = Recipient(campaign);
        var delivery = Guid.NewGuid();
        campaign.Start(Start);
        recipient.MarkQueued(delivery, Start, campaign.ScheduleRevision);
        Assert.Equal(WhatsAppRecipientStatus.Queued, recipient.Status);
        Assert.Equal(Start, recipient.QueuedAtUtc);
        Assert.Null(recipient.SentAtUtc);
        var end = Start.Add(Validity);
        campaign.ExpireWindow(end);
        var accepted = end.AddMinutes(1);
        Assert.True(recipient.MarkAccepted(accepted));
        Assert.False(recipient.MarkAccepted(accepted.AddMinutes(1)));
        recipient.ReturnToPending(accepted);
        Assert.Equal(WhatsAppRecipientStatus.Sent, recipient.Status);
        Assert.Equal(accepted, recipient.SentAtUtc);
        campaign.FinishAfterSettlement(accepted);
        campaign.Reopen();
        campaign.Pause(null, WhatsAppBroadcastPauseReason.ChannelUnavailable, accepted);
        campaign.ExpireWindow(accepted);
        Assert.Equal(WhatsAppBroadcastStatus.Sent, campaign.Status);
        Assert.Null(campaign.PausedReason);
        Assert.True(campaign.Reschedule(accepted.AddHours(2), null, Validity).IsFailure);
    }

    [Theory]
    [InlineData(WhatsAppRecipientStatus.Uncertain)]
    [InlineData(WhatsAppRecipientStatus.Failed)]
    [InlineData(WhatsAppRecipientStatus.Delivered)]
    [InlineData(WhatsAppRecipientStatus.Read)]
    public void Evidence_of_an_attempt_prevents_another_delivery(WhatsAppRecipientStatus evidence)
    {
        var recipient = Recipient(Campaign(null));
        recipient.MarkQueued(Guid.NewGuid(), Start, 1);
        Assert.True(recipient.ConsolidateOutbox(evidence, Start.AddMinutes(1)));
        recipient.ReturnToPending(Start.AddHours(1));
        Assert.Equal(evidence, recipient.Status);
        Assert.NotNull(recipient.OutboxMessageId);
    }

    [Fact]
    public void A_later_policy_increase_cannot_revive_a_resolved_legacy_schedule()
    {
        var campaign = Campaign(Start);
        campaign.TightenWindow(TimeSpan.FromHours(1));
        Assert.True(campaign.IsWindowExpired(Start.AddHours(1), Validity));
        campaign.ExpireWindow(Start.AddHours(1));
        Assert.True(campaign.Reschedule(Start.AddDays(1), null, Validity).IsSuccess);
        Assert.Equal(1, campaign.ScheduleRevision);
        Assert.Equal(Start.AddDays(1).Add(Validity), campaign.EffectiveSendUntilUtc);
    }

    [Fact]
    public void The_recipient_rejects_invalid_queue_metadata_before_changing_state()
    {
        var recipient = Recipient(Campaign(null));
        var id = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => recipient.MarkQueued(Guid.Empty, Start, 0));
        Assert.Throws<ArgumentException>(() => recipient.MarkQueued(id, DateTime.SpecifyKind(Start, DateTimeKind.Unspecified), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => recipient.MarkQueued(id, Start, -1));
        Assert.Equal(WhatsAppRecipientStatus.Pending, recipient.Status);
        recipient.MarkQueued(id, Start, 0);
        Assert.Throws<ArgumentException>(() => recipient.MarkAccepted(DateTime.SpecifyKind(Start, DateTimeKind.Local)));
        Assert.Equal(WhatsAppRecipientStatus.Queued, recipient.Status);
    }

    [Fact]
    public void A_confirmed_withdrawal_releases_only_an_unstarted_delivery()
    {
        var recipient = Recipient(Campaign(null));
        recipient.MarkQueued(Guid.NewGuid(), Start, 1);
        recipient.ReturnToPending(Start.AddMinutes(1));
        Assert.Equal(WhatsAppRecipientStatus.Pending, recipient.Status);
        Assert.Null(recipient.QueuedAtUtc);
        Assert.Null(recipient.OutboxMessageId);
        var id = Guid.NewGuid();
        recipient.MarkQueued(id, Start.AddDays(1), 2);
        Assert.Equal(id, recipient.OutboxMessageId);
        Assert.Equal(2, recipient.ScheduleRevision);
    }

    private static WhatsAppBroadcast Campaign(DateTime? scheduled) =>
        WhatsAppBroadcast.Create("Promo", Guid.NewGuid(), "promo", [], WhatsAppAudienceKind.AllAccepting,
            null, scheduled, 1, new Money(0.01m, CurrencyCode.Create("USD").Value));

    private static WhatsAppBroadcastRecipient Recipient(WhatsAppBroadcast campaign) =>
        WhatsAppBroadcastRecipient.Create(campaign.Id, Guid.NewGuid(), PhoneNumber.Create("+5491155550000").Value, Start);
}
