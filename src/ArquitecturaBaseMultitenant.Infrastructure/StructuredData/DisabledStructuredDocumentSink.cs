using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredDocumentSink : IStructuredDocumentSink
{
    public Task<bool> HasReceiptAsync(Guid sourceMessageId, CancellationToken ct) => Task.FromResult(false);

    public Task<Result<StructuredDocumentReceipt>> ReceiveAsync(StructuredIncomingDocument document, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredDocumentReceipt>(ContractErrors.NotImplemented));
    }
}
