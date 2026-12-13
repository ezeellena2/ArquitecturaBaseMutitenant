using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

public sealed record FormDocumentDuplicateRecordRow(Guid DocumentId, FormDocumentInbox Inbox, Guid DefinitionId, Guid RecordId, string Prefix, int Number,
    DateTime SubmittedAtUtc);

public sealed record FormDocumentReplayRow(FormDocumentInbox Inbox, Guid ReviewerId, uint Version, string Prefix, int Number);
