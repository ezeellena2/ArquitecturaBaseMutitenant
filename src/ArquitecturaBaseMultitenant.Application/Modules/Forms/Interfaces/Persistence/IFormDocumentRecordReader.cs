using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentRecordReader
{
    Task<FormDocumentReplayRow?> FindReplayAsync(Guid recordId, CancellationToken ct);
    Task<FormDocumentDuplicateRecordRow?> FindDuplicateAsync(FormDocument document, string? signature, CancellationToken ct);
}
