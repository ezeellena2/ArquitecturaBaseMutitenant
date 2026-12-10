using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Models.Files;

public sealed record DeleteStoredFiles(Guid? TenantId, IReadOnlyList<Guid> FileIds) : IQueuedMessage;
