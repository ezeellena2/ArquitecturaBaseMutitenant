namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record DiscardFormDocumentActionRequest(Guid DocumentId, uint Version);
public sealed record RecordFormDocumentActionRequest(Guid DocumentId, uint Version);
public sealed record ReopenFormDocumentActionRequest(Guid DocumentId, uint Version);
