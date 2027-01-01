using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Infrastructure.StructuredData;

/// <summary>Sin clasificador habilitado no hay intento, reserva ni acceso al proveedor.</summary>
internal sealed class DisabledRequestClassifier : IRequestClassifier
{
    public Task<Result<RequestClassification>> ClassifyAsync(RequestClassificationInput input,
        Func<CancellationToken, Task<RequestClassificationPermit?>> beforeProviderAttempt, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(Result.Failure<RequestClassification>(ContractErrors.NotImplemented));
    }
}
