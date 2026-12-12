using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public static class AssistantAgentLimits
{
    public const int MinReplyLength = ConversationAgentContractLimits.MinReplyLength;
    public const int ReplyLength = 400;
    public const int PlatformReplyLength = 600;
    public const int MaxReplyLength = ConversationAgentContractLimits.MaxReplyLength;
    public const int MinCount = ConversationAgentContractLimits.MinDailyCount;
    public const int RepliesPerDay = 20;
    public const int PlatformRepliesPerDay = 30;
    public const int FormOffersPerDay = 2;
    public const int MaxCount = ConversationAgentContractLimits.MaxDailyCount;
    public const int MaxReofferDays = ConversationAgentContractLimits.MaxReofferDays;
    public const int MaxCases = ConversationAgentContractLimits.MaxCases;
    public const int MaxSpecialDates = ConversationAgentContractLimits.MaxSpecialDates;
    public const int MaxFaq = ConversationAgentContractLimits.MaxFaq;
    public const int MaxButtons = ConversationAgentContractLimits.MaxButtons;
}
