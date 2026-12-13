using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormDocumentReviewReader
{
    /// <summary>La persona a excluir al abrir la tarea, aun si ya se liberó el archivo.</summary>
    Task<Guid?> FindReviewerAsync(Guid documentId, CancellationToken ct);

    /// <summary>La procedencia que puede acompañar a la respuesta, si conserva su archivo.</summary>
    Task<FormDocumentReviewRow?> FindAsync(Guid documentId, CancellationToken ct);
}
