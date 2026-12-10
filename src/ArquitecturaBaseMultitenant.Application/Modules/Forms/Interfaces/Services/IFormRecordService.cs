using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

/// <summary>Caso de uso de captura validada e inmutable de una respuesta de formulario con numeración correlativa (E14, §6.7 y B9).</summary>
public interface IFormRecordService
{
    Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct);
    Task<Result<StructuredRecordReceipt?>> TryReplayAsync(StructuredRecordCapture capture,
        IReadOnlyList<StructuredRecordFileFingerprint> expectedFiles, CancellationToken ct);
}
