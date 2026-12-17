using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Registra un documento del canal usando el archivo privado que ya guarda la organización.</summary>
public interface IStructuredDocumentSink
{
    Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct);
    Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument document, CancellationToken ct);
}
