using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

public interface IWhatsAppAttentionService
{
    Task<Result<WhatsAppAttentionSettings>> GetAsync(CancellationToken ct);
    Task<Result<WhatsAppAttentionSettings>> SaveAsync(WhatsAppAttentionSettings settings, CancellationToken ct);
    Task<Result<ConversationAgentTestResult>> TestAgentAsync(WhatsAppInbox inbox, IReadOnlyList<string> messages, CancellationToken ct);
    Task<Result<VersionResponse>> SwitchToAssistantAsync(WhatsAppInbox inbox, Guid id, bool pinned, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> PinAsync(WhatsAppInbox inbox, Guid id, bool pinned, uint version, CancellationToken ct);
    Task<Result<VersionResponse>> ResolveAsync(WhatsAppInbox inbox, Guid id, uint version, CancellationToken ct);
}
