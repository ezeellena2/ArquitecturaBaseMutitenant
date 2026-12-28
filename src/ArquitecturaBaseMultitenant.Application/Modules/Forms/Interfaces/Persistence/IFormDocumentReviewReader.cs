using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentReviewReader
{
    /// <summary>La procedencia que puede acompañar a la respuesta, si conserva su archivo.</summary>
    Task<FormDocumentReviewRow?> FindAsync(Guid documentId, CancellationToken ct);
}
