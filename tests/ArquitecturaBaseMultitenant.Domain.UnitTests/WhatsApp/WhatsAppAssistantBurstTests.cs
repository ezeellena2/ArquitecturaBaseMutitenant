using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppAssistantBurstTests
{
    private static readonly DateTime StartUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_claim_uses_storage_precision_and_accepts_a_legacy_submicrosecond_signal()
    {
        var chat = Open();
        var message = Guid.NewGuid();
        var due = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(message, StartUtc.AddTicks(3), null));

        Assert.Equal(StartUtc.AddSeconds(4), due);
        Assert.True(chat.IsAssistantBurstCurrent(message, due.AddTicks(3)));
        Assert.False(chat.IsAssistantBurstCurrent(message, due.AddTicks(TimeSpan.TicksPerMicrosecond)));
    }

    [Fact]
    public void The_burst_keeps_the_opening_trace_and_caps_continuous_messages_at_fifteen_seconds()
    {
        var chat = Open();
        const string firstTrace = "00-0123456789abcdef0123456789abcdef-0123456789abcdef-01";
        var original = Guid.NewGuid();
        var newest = Guid.NewGuid();
        Assert.Equal(StartUtc.AddSeconds(4), chat.ScheduleAssistantBurst(original, StartUtc, firstTrace));
        foreach (var seconds in new[] { 3, 6, 9, 12 })
            chat.ScheduleAssistantBurst(Guid.NewGuid(), StartUtc.AddSeconds(seconds), null);
        var capped = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(newest, StartUtc.AddSeconds(14), null));
        Assert.Equal(StartUtc.AddSeconds(15), capped);
        Assert.Equal(firstTrace, chat.AssistantBurstTraceParent);
        Assert.False(chat.IsAssistantBurstCurrent(original, capped));
        Assert.True(chat.IsAssistantBurstCurrent(newest, capped));
        Assert.True(chat.CompleteAssistantBurst(newest, capped));
        Assert.Null(chat.AssistantBurstTraceParent);
        Assert.Null(chat.AssistantBurstMessageId);
    }

    [Fact]
    public void Taking_the_conversation_invalidates_the_pending_burst_and_the_window_must_be_open()
    {
        var chat = Open();
        var message = Guid.NewGuid();
        var due = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(message, StartUtc, null));
        chat.BeginManualAttention(Guid.NewGuid(), StartUtc.AddSeconds(1));
        Assert.False(chat.IsAssistantBurstCurrent(message, due));
        Assert.Null(chat.AssistantBurstMessageId);
        Assert.Null(Open().ScheduleAssistantBurst(message, StartUtc.AddHours(25), null));
    }

    [Fact]
    public void Taking_an_already_manual_chat_invalidates_its_draft_and_any_pending_suggestion()
    {
        var chat = Open();
        chat.BeginManualAttention(Guid.NewGuid(), StartUtc);
        var message = Guid.NewGuid();
        var due = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(message, StartUtc, null, manual: true));
        chat.SetAssistantDraft(Guid.NewGuid());
        Assert.True(chat.IsAssistantBurstCurrent(message, due, manual: true));
        chat.BeginManualAttention(Guid.NewGuid(), StartUtc.AddSeconds(1));
        Assert.Null(chat.AssistantDraftActionId);
        Assert.False(chat.IsAssistantBurstCurrent(message, due, manual: true));
    }

    [Fact]
    public void A_burst_is_due_until_it_is_answered_or_there_is_nothing_to_answer()
    {
        var chat = Open();
        Assert.False(chat.HasAssistantBurstDue);
        var message = Guid.NewGuid();
        var due = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(message, StartUtc, null));
        Assert.True(chat.HasAssistantBurstDue);
        // Mientras un turno la tiene reservada todavía puede llevarse un audio que llega tarde.
        chat.ClaimAssistantBurst(StartUtc.AddMinutes(2));
        Assert.True(chat.HasAssistantBurstDue);
        chat.ParkAssistantBurst();
        Assert.False(chat.HasAssistantBurstDue);

        due = Assert.IsType<DateTime>(chat.ScheduleAssistantBurst(message, StartUtc.AddMinutes(3), null));
        Assert.True(chat.CompleteAssistantBurst(message, due));
        Assert.False(chat.HasAssistantBurstDue);
    }

    private static WhatsAppChat Open()
    {
        var chat = WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+5491155550123").Value, Guid.NewGuid(), StartUtc);
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RecordInbound(StartUtc, "Hola");
        return chat;
    }
}
