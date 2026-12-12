using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Common;

public static class ConversationAgentErrors
{
    public const string UnavailableCode = "Conversation.Agent.Unavailable";

    public static readonly Error Unavailable = Error.ServiceUnavailable(UnavailableCode,
        "The conversation service is unavailable.");
}
