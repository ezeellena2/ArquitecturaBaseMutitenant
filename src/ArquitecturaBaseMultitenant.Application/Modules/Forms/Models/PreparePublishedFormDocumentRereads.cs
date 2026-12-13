using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record PreparePublishedFormDocumentRereads(Guid? TenantId, Guid DefinitionId, Guid VersionId,
    Guid? After = null, Guid? DocumentId = null) : IQueuedMessage;
