using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Adaptador del módulo Formularios al puerto neutral <see cref="IStructuredRecordSink"/> (E14, §6.7, §7 y B9).</summary>
internal sealed class FormRecordSink(IFormRecordService records) : IStructuredRecordSink
{
    public Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct) =>
        records.CaptureAsync(capture, ct);

    public Task<Result<StructuredRecordReceipt?>> TryReplayAsync(StructuredRecordCapture capture,
        IReadOnlyList<StructuredRecordFileFingerprint> expectedFiles, CancellationToken ct) =>
        records.TryReplayAsync(capture, expectedFiles, ct);
}
