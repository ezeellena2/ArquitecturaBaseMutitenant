using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>
/// Sin un receptor de respuestas instalado, rechaza definitivamente la captura para que la sesión del canal no se reintente en bucle.
/// </summary>
internal sealed class DisabledStructuredRecordSink : IStructuredRecordSink
{
    private static readonly Error UnavailableError = Error.Conflict(
        "StructuredData.Sink.Unavailable",
        "Structured record sink is not available.");

    public Task<Result<StructuredRecordReceipt>> CaptureAsync(StructuredRecordCapture capture, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(capture);
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredRecordReceipt>(UnavailableError));
    }
}
