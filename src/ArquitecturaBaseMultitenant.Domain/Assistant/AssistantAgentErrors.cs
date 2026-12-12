using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Assistant;

public static class AssistantAgentErrors
{
    public static readonly Error Invalid = Error.Validation("Assistant.Agent.Invalid", "Check this assistant setting.");
    public static readonly Error InvalidKnowledge = Error.Validation("Assistant.Knowledge.Invalid", "Check this business information field.");
}
