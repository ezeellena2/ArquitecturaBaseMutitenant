using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordCardFileReader
{
    /// <summary>Metadatos de archivos de las respuestas de la organización ya autorizadas para las tarjetas.</summary>
    Task<IReadOnlyList<FormRecordFileRow>> ListCardFilesAsync(Guid[] recordIds, CancellationToken ct);
}
