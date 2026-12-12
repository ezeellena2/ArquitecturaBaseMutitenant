using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record AssistantAgentSnapshotRow(AssistantAgent? Agent, AssistantKnowledge? Knowledge);
