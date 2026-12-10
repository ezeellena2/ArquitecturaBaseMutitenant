using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>
/// Puerto neutral por el que un canal externo entrega una respuesta recibida para su validación contra la versión sellada y su
/// numeración correlativa.
/// </summary>
public interface IStructuredRecordSink
{
    /// <summary>Desde esta llamada el receptor se encarga de confirmar o descartar todos los archivos entregados.</summary>
    Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct);

    /// <summary>Recupera una captura anterior del mismo recibo. Si todavía no se guardó, devuelve éxito con null.</summary>
    Task<Result<StructuredRecordReceipt?>> TryReplayAsync(
        StructuredRecordCapture capture,
        IReadOnlyList<StructuredRecordFileFingerprint> expectedFiles,
        CancellationToken ct) => Task.FromResult(Result.Success<StructuredRecordReceipt?>(null));
}
