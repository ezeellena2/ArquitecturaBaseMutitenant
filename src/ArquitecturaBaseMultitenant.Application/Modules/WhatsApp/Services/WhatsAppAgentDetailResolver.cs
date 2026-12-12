using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;

internal sealed class WhatsAppAgentDetailResolver(IConversationAgentReader agents)
{
    internal async Task<Result<WhatsAppAgentDetailResponse>> ReadAsync(Guid id, CancellationToken ct)
    {
        var loaded = await agents.GetAsync(id, ct);
        if (loaded.IsFailure) return loaded.Error;
        var config = loaded.Value;
        if (config.Identity is not { } identity) return ConversationAgentErrors.NotFound;
        return new WhatsAppAgentDetailResponse(identity.Id, identity.Name, identity.IsPrimary, identity.IsActive,
            config.Profile, config.Cases, config.Limits, config.Version, config.Knowledge, config.KnowledgeVersion, config.ConversationQuota)
        {
            Maximums = config.Maximums,
        };
    }

    internal static IdempotentReplayResponse<WhatsAppAgentDetailResponse> Created(WhatsAppAgentDetailResponse detail) =>
        IdempotentReplayResponse.Json(IConversationAgentCreationService.ReferenceKind, detail.Id, 201, detail,
            $"/api/organization/whatsapp/assistant/agents/{detail.Id:D}");
}
