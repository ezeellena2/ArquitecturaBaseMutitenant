using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppAssistantActionTests
{
    private static readonly DateTime DecidedAtUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_decision_and_a_draft_keep_the_assistant_that_made_them()
    {
        var chat = Guid.NewGuid();
        var turn = Guid.NewGuid();
        var appliedBy = Guid.NewGuid();
        var suggestedBy = Guid.NewGuid();

        var applied = WhatsAppAssistantAction.Decide(chat, turn, 0, "OfferForm", null, Guid.NewGuid(), null, DecidedAtUtc, appliedBy);
        var draft = WhatsAppAssistantAction.Suggest(chat, turn, "AnswerFromKnowledge", "borrador", DecidedAtUtc, suggestedBy);

        Assert.Equal(appliedBy, applied.AgentId);
        Assert.Equal(suggestedBy, draft.AgentId);
    }

    [Fact]
    public void An_expired_outbox_refunds_once_and_excludes_a_late_provider_attempt()
    {
        var action = Charged();
        var expired = DecidedAtUtc.AddMinutes(15);
        Assert.True(action.TryConsolidate(expired));
        Assert.True(action.TryReleaseQuota(expired));
        Assert.False(action.TryReleaseQuota(expired));
        Assert.False(action.TryConsolidate(expired));
        Assert.False(action.MarkProviderAttempt(expired));
    }

    [Fact]
    public void A_provider_attempt_preserves_the_reservation_and_accepts_one_touch_on_the_prompt()
    {
        var action = Charged();
        Assert.False(action.TrySelectButton(0));
        Assert.True(action.MarkProviderAttempt(DecidedAtUtc.AddSeconds(1)));
        Assert.True(action.TrySelectButton(0));
        Assert.False(action.TrySelectButton(0));
        Assert.False(action.TrySelectButton(1));
        Assert.False(action.TryReleaseQuota(DecidedAtUtc.AddMinutes(15)));
    }

    private static WhatsAppAssistantAction Charged()
    {
        var action = WhatsAppAssistantAction.Decide(Guid.NewGuid(), Guid.NewGuid(), 0, "AskButtons", null, null, null, DecidedAtUtc);
        action.SealDelivery(Guid.NewGuid(), Guid.NewGuid());
        action.SealQuota(1, "civil:2026-12-12", new string('a', 64));
        return action;
    }
}
