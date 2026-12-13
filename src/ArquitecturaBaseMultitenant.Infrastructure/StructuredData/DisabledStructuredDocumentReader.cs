using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

internal sealed class DisabledStructuredDocumentReader : IStructuredDocumentReader
{
    public Task<Result<StructuredDocumentClassification>> ClassifyAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredDocumentClassification>(ContractErrors.NotImplemented));
    }

    public Task<Result<StructuredDocumentExtraction>> ExtractAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredDocumentExtraction>(ContractErrors.NotImplemented));
    }

    public Task<Result<StructuredDocumentSheetMap>> MapSheetAsync(StructuredDocumentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<StructuredDocumentSheetMap>(ContractErrors.NotImplemented));
    }
}
