using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record ReadFormDocument(Guid? TenantId, Guid DocumentId, Guid ChannelId) : IQueuedMessage;

public sealed record ExtractFormDocument(Guid? TenantId, Guid DocumentId, Guid ChannelId, Guid OperationId) : IQueuedMessage
{
    public Guid? TargetDefinitionId { get; init; }
    public Guid? TargetVersionId { get; init; }
    public bool FromPublishedAuthoring { get; init; }
}
