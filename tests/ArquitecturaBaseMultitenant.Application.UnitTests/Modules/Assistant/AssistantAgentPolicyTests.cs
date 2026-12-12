using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantAgentPolicyTests
{
    [Fact]
    public void Overnight_slot_can_end_the_following_day()
    {
        var knowledge = WithMonday([new("22:00", "02:00", true)]);

        Assert.Null(AssistantAgentPolicy.ValidateKnowledge(knowledge));
    }

    [Fact]
    public void Overnight_slot_cannot_overlap_a_slot_on_the_following_day()
    {
        var knowledge = WithMonday([new("22:00", "02:00", true)], new(ConversationBusinessDayState.Open, [new("01:30", "09:00", false)]));

        Assert.Equal(AssistantAgentErrors.InvalidKnowledge.Code, AssistantAgentPolicy.ValidateKnowledge(knowledge)?.Code);
    }

    [Fact]
    public void Rejects_a_fifth_slot()
    {
        var knowledge = WithMonday([new("09:00", "09:15", false), new("10:00", "10:15", false),
            new("11:00", "11:15", false), new("12:00", "12:15", false), new("13:00", "13:15", false)]);

        Assert.Equal(AssistantAgentErrors.InvalidKnowledge.Code, AssistantAgentPolicy.ValidateKnowledge(knowledge)?.Code);
    }

    [Fact]
    public void Rejects_duplicate_special_dates_and_incomplete_faqs()
    {
        var knowledge = WithMonday([]);
        var special = new ConversationKnowledgeSpecialDate(new DateOnly(2026, 12, 25), ConversationBusinessDayState.Closed, []);

        Assert.Equal(AssistantAgentErrors.InvalidKnowledge.Code,
            AssistantAgentPolicy.ValidateKnowledge(knowledge with { Hours = knowledge.Hours with { SpecialDates = [special, special] } })?.Code);
        Assert.Equal(AssistantAgentErrors.InvalidKnowledge.Code,
            AssistantAgentPolicy.ValidateKnowledge(knowledge with { Faq = [new(Guid.NewGuid(), "How to order?", "")] })?.Code);
    }

    [Fact]
    public void Rejects_an_existing_choice_above_the_platform_ceiling()
    {
        var defaults = new ConversationAgentInboxLimits(400, 20, 2, null);
        var limits = new ConversationAgentLimits(defaults, defaults with { FormOffersPerDay = 9 });
        var caps = new ConversationAgentInboxLimits(600, 30, 8, null);

        Assert.Equal(AssistantAgentErrors.Invalid.Code, AssistantAgentPolicy.ValidateLimits(limits, caps)?.Code);
    }

    private static ConversationAgentKnowledge WithMonday(ConversationKnowledgeSlot[] slots, ConversationKnowledgeDay? tuesday = null)
    {
        var unspecified = new ConversationKnowledgeDay(ConversationBusinessDayState.Unknown, []);
        var monday = slots.Length == 0 ? unspecified : new ConversationKnowledgeDay(ConversationBusinessDayState.Open, slots);
        return new(new("", ""), new(ConversationBusinessLocationKind.Unknown, null, null, null),
            new([monday, tuesday ?? unspecified, unspecified, unspecified, unspecified, unspecified, unspecified], []), null, null, []);
    }
}
