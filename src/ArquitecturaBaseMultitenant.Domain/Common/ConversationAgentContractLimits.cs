namespace ArquitecturaBaseMultitenant.Domain.Common;

public static class ConversationAgentContractLimits
{
    public const int MaxCases = 50;
    public const int MaxSpecialDates = 32;
    public const int MaxFaq = 20;
    public const int MaxButtons = 3;
    public const int MaxUsedFields = 40;
    public const int MinReplyLength = 100;
    public const int MaxReplyLength = 1000;
    public const int MinDailyCount = 1;
    public const int MaxDailyCount = 50;
    public const int MaxReofferDays = 365;
}
