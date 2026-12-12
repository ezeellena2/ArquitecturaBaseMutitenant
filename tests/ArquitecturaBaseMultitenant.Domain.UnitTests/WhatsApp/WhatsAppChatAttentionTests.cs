using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppChatAttentionTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(WhatsAppAttentionReturnRule.Idle, 29, false, false, false)]
    [InlineData(WhatsAppAttentionReturnRule.Idle, 30, false, false, true)]
    [InlineData(WhatsAppAttentionReturnRule.Idle, 50, false, true, false)]
    [InlineData(WhatsAppAttentionReturnRule.Resolved, 50, false, false, false)]
    [InlineData(WhatsAppAttentionReturnRule.Resolved, 1, true, false, true)]
    [InlineData(WhatsAppAttentionReturnRule.Never, 50, true, false, false)]
    public void A_human_conversation_returns_only_by_its_policy_on_a_new_message(WhatsAppAttentionReturnRule rule,
        int minutes, bool resolved, bool pinned, bool expected)
    {
        var chat = Open();
        var owner = Guid.NewGuid();
        chat.ChangeAttention(WhatsAppAttentionMode.Person, pinned, owner, StartUtc);
        if (resolved) chat.ResolveAttention(StartUtc);
        var settings = WhatsAppInboxAttention.Create(WhatsAppInbox.Customers);
        settings.Configure(WhatsAppAttentionMode.Assistant, rule, rule == WhatsAppAttentionReturnRule.Idle ? 30 : null);

        var changed = chat.ReturnAttention(settings, StartUtc.AddMinutes(minutes));

        Assert.Equal(expected, changed is not null);
        Assert.Equal(expected ? WhatsAppAttentionMode.Assistant : WhatsAppAttentionMode.Person, chat.AttentionMode);
        if (changed is not null)
        {
            Assert.Null(changed.ChangedByUserId);
            Assert.Equal(StartUtc.AddMinutes(minutes), changed.ChangedAtUtc);
        }
    }

    [Fact]
    public void Returning_to_the_assistant_releases_the_person_but_keeps_the_team_that_chooses_who_answers()
    {
        var chat = Open();
        var sales = Guid.NewGuid();
        var owner = Guid.NewGuid();
        chat.ChangeAttention(WhatsAppAttentionMode.Assistant, false, null, StartUtc);
        chat.RouteToTeam(sales);
        chat.HandoffAttention(WhatsAppNeedsPersonReason.DailyOfferLimit, StartUtc.AddMinutes(1));
        chat.BeginManualAttention(owner, StartUtc.AddMinutes(2));
        Assert.True(chat.Take(owner, StartUtc.AddMinutes(2)).IsSuccess);

        chat.ChangeAttention(WhatsAppAttentionMode.Assistant, false, owner, StartUtc.AddMinutes(3));

        Assert.Equal(sales, chat.TeamId);
        Assert.Null(chat.AssigneeUserId);
        Assert.Null(chat.TakenAtUtc);
    }

    [Fact]
    public void The_automatic_return_to_the_assistant_keeps_the_team()
    {
        var chat = Open();
        var sales = Guid.NewGuid();
        chat.ChangeAttention(WhatsAppAttentionMode.Person, false, Guid.NewGuid(), StartUtc);
        chat.RouteToTeam(sales);
        var settings = WhatsAppInboxAttention.Create(WhatsAppInbox.Customers);
        settings.Configure(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Idle, 30);

        Assert.NotNull(chat.ReturnAttention(settings, StartUtc.AddMinutes(30)));

        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.Equal(sales, chat.TeamId);
    }

    [Fact]
    public void A_human_take_invalidates_the_pending_turn_and_clears_a_handoff_once()
    {
        var chat = Open();
        var owner = Guid.NewGuid();
        var assistant = Assert.IsType<WhatsAppChatModeChange>(
            chat.ChangeAttention(WhatsAppAttentionMode.Assistant, false, owner, StartUtc));
        Assert.Equal(owner, assistant.ChangedByUserId);
        Assert.True(chat.ScheduleAttentionTurn(StartUtc.AddSeconds(4)));
        Assert.True(chat.IsAttentionTurnCurrent(StartUtc.AddSeconds(4)));

        chat.HandoffAttention(WhatsAppNeedsPersonReason.AssistantFailed, StartUtc.AddSeconds(5));
        Assert.NotNull(chat.NeedsPersonAtUtc);
        Assert.False(chat.IsAttentionTurnCurrent(StartUtc.AddSeconds(4)));
        Assert.Null(chat.BeginManualAttention(owner, StartUtc.AddSeconds(6)));
        Assert.Null(chat.NeedsPersonAtUtc);
        Assert.Null(chat.TurnDueAtUtc);
    }

    [Fact]
    public void A_stale_message_and_an_unanswered_handoff_never_return_to_automatic_attention()
    {
        var chat = Open();
        chat.ChangeAttention(WhatsAppAttentionMode.Assistant, false, null, StartUtc);
        chat.HandoffAttention(WhatsAppNeedsPersonReason.DailyReplyLimit, StartUtc.AddMinutes(1));
        var settings = WhatsAppInboxAttention.Create(WhatsAppInbox.Customers);
        settings.Configure(WhatsAppAttentionMode.Assistant, WhatsAppAttentionReturnRule.Idle, 30);
        Assert.Null(chat.ReturnAttention(settings, StartUtc.AddHours(1)));

        chat.BeginManualAttention(Guid.NewGuid(), StartUtc.AddHours(2));
        chat.RecordOutbound(StartUtc.AddHours(2), "Respuesta");
        Assert.Null(chat.ReturnAttention(settings, StartUtc.AddMinutes(40)));
    }

    [Theory]
    [InlineData(WhatsAppNeedsPersonReason.DailyReplyLimit, 20, 20)]
    [InlineData(WhatsAppNeedsPersonReason.DailyOfferLimit, 2, 2)]
    [InlineData(WhatsAppNeedsPersonReason.AssistantFailed, 20, null)]
    public void Only_daily_quota_handoffs_keep_the_effective_limit(WhatsAppNeedsPersonReason reason,
        int effectiveLimit, int? expected)
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);

        chat.HandoffAttention(reason, StartUtc.AddSeconds(5), effectiveLimit);

        Assert.Equal(expected, chat.NeedsPersonReplyLimit);
    }

    [Fact]
    public void Reapplying_the_same_pin_preserves_mode_and_the_pending_turn()
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        var dueAtUtc = StartUtc.AddSeconds(4);
        Assert.True(chat.ScheduleAttentionTurn(dueAtUtc));

        chat.PinAttention(true);
        chat.PinAttention(true);

        Assert.True(chat.Pinned);
        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.True(chat.IsAttentionTurnCurrent(dueAtUtc));
    }

    [Fact]
    public void An_older_turn_cannot_clear_the_deadline_of_a_newer_turn()
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        var firstDueAtUtc = StartUtc.AddSeconds(4);
        var nextDueAtUtc = StartUtc.AddSeconds(9);
        Assert.True(chat.ScheduleAttentionTurn(firstDueAtUtc));
        Assert.True(chat.ScheduleAttentionTurn(nextDueAtUtc));

        Assert.False(chat.CompleteAttentionTurn(firstDueAtUtc));
        Assert.True(chat.IsAttentionTurnCurrent(nextDueAtUtc));
        Assert.True(chat.CompleteAttentionTurn(nextDueAtUtc));
        Assert.Null(chat.TurnDueAtUtc);
    }

    [Fact]
    public void The_team_menu_is_reminded_once_and_the_reminder_is_forgotten_when_the_menu_ends()
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        Assert.False(chat.AwaitsAssistantTeamMenuReminder);
        var menu = Guid.NewGuid();
        chat.AwaitAssistantTeamMenu(menu);
        Assert.True(chat.AwaitsAssistantTeamMenuReminder);

        var reminder = Guid.NewGuid();
        chat.AwaitAssistantTeamMenu(reminder, reminder: true);
        Assert.Equal<Guid?>(reminder, chat.AssistantTeamMenuOutboxId);
        Assert.False(chat.AwaitsAssistantTeamMenuReminder);
        Assert.Throws<InvalidOperationException>(() => chat.AwaitAssistantTeamMenu(Guid.NewGuid(), reminder: true));

        chat.CompleteAssistantTeamMenu();
        Assert.Null(chat.AssistantTeamMenuOutboxId);
        Assert.Null(chat.AssistantTeamMenuReminderOutboxId);
        Assert.False(chat.AwaitsAssistantTeamMenuReminder);
        Assert.Throws<InvalidOperationException>(() => chat.AwaitAssistantTeamMenu(Guid.NewGuid(), reminder: true));

        // Un menú nuevo (otra conversación) vuelve a admitir un recordatorio.
        chat.AwaitAssistantTeamMenu(Guid.NewGuid());
        Assert.True(chat.AwaitsAssistantTeamMenuReminder);
    }

    private static WhatsAppChat Open() =>
        WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+5491155550123").Value, Guid.NewGuid(), StartUtc);
}
