using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentReceiveService
{
    Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct);
    Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument incoming, CancellationToken ct);
}
