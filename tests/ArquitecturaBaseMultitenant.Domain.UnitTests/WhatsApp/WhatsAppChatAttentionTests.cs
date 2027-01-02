using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppChatAttentionTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("automatic")]
    [InlineData("taken")]
    [InlineData("released")]
    [InlineData("phone")]
    [InlineData("resolved")]
    [InlineData("reply")]
    [InlineData("new-input")]
    public void Only_the_live_unanswered_recovered_reply_can_restore_attention_once(string scenario)
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        var inbound = Guid.NewGuid();
        var reply = Guid.NewGuid();
        chat.RecordInbound(StartUtc, "Consulta");
        chat.RecordOutbound(StartUtc, "Respuesta");
        chat.TrackAutomaticReply(reply);
        var later = StartUtc.AddMinutes(1);
        if (scenario is "taken" or "released")
        {
            Assert.True(chat.Take(Guid.NewGuid(), later).IsSuccess);
            if (scenario == "released") chat.ReleaseToAssistant();
        }
        if (scenario == "phone") chat.RecordPhoneEcho(later, "Contesté");
        if (scenario == "resolved") chat.ResolveAttention(later);
        if (scenario == "reply") chat.RecordOutbound(later, "Otra respuesta");
        if (scenario == "new-input") chat.RecordInbound(later, "Otra pregunta");
        var closed = StartUtc + WhatsAppChatBase.Window;
        Assert.False(chat.RestorePausedReply(inbound, Guid.NewGuid(), closed));
        var restore = chat.RestorePausedReply(inbound, reply, closed);
        Assert.Equal(scenario == "automatic", restore);
        if (!restore) return;
        Assert.False(chat.RestorePausedReply(inbound, reply, closed.AddSeconds(1)));
        Assert.Equal(closed, chat.WaitsForPersonSince(assistantAttends: true));
        Assert.True(chat.AwaitingReply);
        Assert.Equal(WhatsAppAttentionMode.Assistant, chat.AttentionMode);
        Assert.Null(chat.NeedsPersonReason);
        Assert.Null(chat.AssigneeUserId);
        chat.RecordPhoneEcho(closed.AddSeconds(2), "Atendido");
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: true));
    }

    [Fact]
    public void An_entry_the_assistant_never_reached_waits_for_a_person_only_after_its_window_closes()
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        var inbound = Guid.NewGuid();
        chat.RecordInbound(StartUtc, "Consulta");
        var closed = StartUtc + WhatsAppChatBase.Window;
        Assert.False(chat.RestoreExpiredInbound(inbound, closed.AddTicks(-1)));
        Assert.True(chat.RestoreExpiredInbound(inbound, closed));
        Assert.Equal(closed, chat.WaitsForPersonSince(assistantAttends: true));
        Assert.Equal(inbound, chat.WaitingAfterPauseMessageId);
        Assert.False(chat.RestoreExpiredInbound(inbound, closed.AddSeconds(1)));
    }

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

    [Fact]
    public void A_chat_waits_for_a_person_from_the_handoff_and_not_while_the_assistant_attends_it()
    {
        var chat = Open();
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RecordInbound(StartUtc, "Consulta");
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: true));
        // Con el módulo del asistente apagado nadie lo contesta: espera desde que escribió.
        Assert.Equal(StartUtc, chat.WaitsForPersonSince(assistantAttends: false));

        chat.RecordOutbound(StartUtc.AddMinutes(1), "Respuesta del asistente");
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: false));
        chat.RecordInbound(StartUtc.AddMinutes(20), "Otra consulta");
        Assert.Equal(StartUtc.AddMinutes(20), chat.WaitsForPersonSince(assistantAttends: false));

        chat.HandoffAttention(WhatsAppNeedsPersonReason.RequestedPerson, StartUtc.AddMinutes(21));
        chat.RecordOutbound(StartUtc.AddMinutes(21), "Te paso con una persona");
        Assert.Equal(StartUtc.AddMinutes(21), chat.WaitsForPersonSince(assistantAttends: true));
        // Pasarlo a otro equipo no lo atiende, aunque el último mensaje sea la despedida del asistente.
        chat.Transfer(Guid.NewGuid(), userId: null, StartUtc.AddMinutes(23));
        Assert.Equal(StartUtc.AddMinutes(21), chat.WaitsForPersonSince(assistantAttends: true));

        var owner = Guid.NewGuid();
        Assert.True(chat.Take(owner, StartUtc.AddMinutes(25)).IsSuccess);
        chat.BeginManualAttention(owner, StartUtc.AddMinutes(25));
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: true));
        chat.Transfer(Guid.NewGuid(), userId: null, StartUtc.AddMinutes(26));
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Resolving_a_chat_that_nobody_took_ends_its_wait(bool handedOff)
    {
        var chat = Open();
        if (handedOff) chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RouteToTeam(Guid.NewGuid());
        chat.RecordInbound(StartUtc, "Consulta");
        if (handedOff)
        {
            chat.HandoffAttention(WhatsAppNeedsPersonReason.RequestedPerson, StartUtc.AddMinutes(1));
            chat.RecordOutbound(StartUtc.AddMinutes(1), "Te paso con una persona");
        }

        chat.ResolveAttention(StartUtc.AddMinutes(5));
        Assert.Null(chat.WaitsForPersonSince(assistantAttends: true));
        // Como al atenderlo, pasarlo después a otro equipo no revive la espera, aunque su último mensaje siga sin respuesta.
        chat.Transfer(Guid.NewGuid(), userId: null, StartUtc.AddMinutes(6));
        Assert.Equal((!handedOff, null), (chat.AwaitingReply, chat.WaitsForPersonSince(assistantAttends: true)));

        // Lo próximo que escriba empieza otra espera, no sigue la de antes.
        chat.ObserveAttentionInbound(StartUtc.AddMinutes(10));
        chat.RecordInbound(StartUtc.AddMinutes(10), "Otra consulta");
        Assert.Equal(StartUtc.AddMinutes(10), chat.WaitsForPersonSince(assistantAttends: true));
    }

    [Fact]
    public void Releasing_a_resolved_chat_does_not_make_it_wait_again()
    {
        var chat = Open();
        chat.RouteToTeam(Guid.NewGuid());
        chat.RecordInbound(StartUtc, "Consulta");
        Assert.True(chat.Take(Guid.NewGuid(), StartUtc.AddMinutes(1)).IsSuccess);
        chat.ResolveAttention(StartUtc.AddMinutes(5));

        // Quien lo tenía perdió el acceso a la bandeja.
        chat.Transfer(null, null, StartUtc.AddMinutes(6));

        Assert.Equal((false, true, null), (chat.IsTaken, chat.AwaitingReply, chat.WaitsForPersonSince(assistantAttends: true)));
        chat.ObserveAttentionInbound(StartUtc.AddMinutes(10));
        chat.RecordInbound(StartUtc.AddMinutes(10), "Otra consulta");
        Assert.Equal(StartUtc.AddMinutes(10), chat.WaitsForPersonSince(assistantAttends: true));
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

    [Fact]
    public void Transferring_an_assistant_chat_to_a_person_or_team_switches_to_manual_and_keeps_release_and_return_working()
    {
        var lucia = Guid.NewGuid();
        var juan = Guid.NewGuid();
        var ventas = Guid.NewGuid();

        var toPerson = Open();
        toPerson.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        toPerson.RecordInbound(StartUtc, "Hola");
        Assert.NotNull(toPerson.ScheduleAssistantBurst(Guid.NewGuid(), StartUtc.AddSeconds(1), null));
        var personChange = Assert.IsType<WhatsAppChatModeChange>(
            toPerson.TransferToManualAttention(null, juan, lucia, StartUtc.AddMinutes(2)));
        Assert.Equal((WhatsAppAttentionMode.Person, (Guid?)juan, (DateTime?)null, (DateTime?)null),
            (toPerson.AttentionMode, toPerson.AssigneeUserId, toPerson.TurnDueAtUtc, toPerson.WaitingSinceUtc));
        Assert.Equal((WhatsAppAttentionMode.Assistant, WhatsAppAttentionMode.Person, WhatsAppChatModeChangeReason.Manual, (Guid?)lucia),
            (personChange.PreviousMode, personChange.Mode, personChange.Reason, personChange.ChangedByUserId));

        // Soltarlo (por pérdida de acceso) y devolverlo al Asistente siguen igual que antes.
        toPerson.Transfer(null, null, StartUtc.AddMinutes(3));
        Assert.Equal((WhatsAppAttentionMode.Person, (Guid?)null), (toPerson.AttentionMode, toPerson.AssigneeUserId));
        var returned = Assert.IsType<WhatsAppChatModeChange>(
            toPerson.ChangeAttention(WhatsAppAttentionMode.Assistant, false, lucia, StartUtc.AddMinutes(4)));
        Assert.Equal(WhatsAppAttentionMode.Assistant, toPerson.AttentionMode);
        Assert.Equal(lucia, returned.ChangedByUserId);

        var toTeam = Open();
        toTeam.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        toTeam.RecordInbound(StartUtc, "Consulta");
        toTeam.RecordOutbound(StartUtc.AddMinutes(1), "Te respondo");
        var teamChange = Assert.IsType<WhatsAppChatModeChange>(
            toTeam.TransferToManualAttention(ventas, null, lucia, StartUtc.AddMinutes(5)));
        Assert.Equal((WhatsAppAttentionMode.Person, (Guid?)ventas, (Guid?)null, (DateTime?)StartUtc.AddMinutes(5)),
            (toTeam.AttentionMode, toTeam.TeamId, toTeam.AssigneeUserId, toTeam.WaitsForPersonSince(assistantAttends: true)));
        Assert.Equal((WhatsAppAttentionMode.Assistant, WhatsAppAttentionMode.Person, WhatsAppChatModeChangeReason.Manual, (Guid?)lucia),
            (teamChange.PreviousMode, teamChange.Mode, teamChange.Reason, teamChange.ChangedByUserId));
    }

    private static WhatsAppChat Open() =>
        WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+5491155550123").Value, Guid.NewGuid(), StartUtc);
}
