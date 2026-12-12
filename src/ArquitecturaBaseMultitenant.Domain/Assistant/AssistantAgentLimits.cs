using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public static class AssistantAgentLimits
{
    public const int MinReplyLength = 100;
    public const int ReplyLength = 400;
    public const int PlatformReplyLength = 600;
    public const int MaxReplyLength = 1000;
    public const int MinCount = 1;
    public const int RepliesPerDay = 20;
    public const int PlatformRepliesPerDay = 30;
    public const int FormOffersPerDay = 2;
    public const int MaxCount = 50;
    public const int MaxReofferDays = 365;
    public const int MaxCases = ConversationAgentContractLimits.MaxCases;
    public const int MaxSpecialDates = ConversationAgentContractLimits.MaxSpecialDates;
    public const int MaxFaq = ConversationAgentContractLimits.MaxFaq;
    public const int MaxButtons = ConversationAgentContractLimits.MaxButtons;
}
