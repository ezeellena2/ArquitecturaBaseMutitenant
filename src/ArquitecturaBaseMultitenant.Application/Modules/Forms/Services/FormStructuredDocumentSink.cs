using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormStructuredDocumentSink(IFormDocumentReceiveService receiver) : IStructuredDocumentSink
{
    public Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct) => receiver.HasReceiptAsync(sourceMessageId, ct);

    public Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument incoming, CancellationToken ct) =>
        receiver.ReceiveAsync(incoming, ct);
}
