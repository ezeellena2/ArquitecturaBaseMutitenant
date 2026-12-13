using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;

public sealed record TranscribeAssistantAudio(Guid? TenantId, Guid RequestId) : IQueuedMessage;
