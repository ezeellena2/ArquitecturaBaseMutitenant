namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentFileReader
{
    Task<bool> ExistsAsync(Guid documentId, Guid fileId, CancellationToken ct);
}
