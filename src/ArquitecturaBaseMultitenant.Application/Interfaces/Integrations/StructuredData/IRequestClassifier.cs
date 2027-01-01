using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;

/// <summary>Clasificación opcional. Antes de salir, exigir autorización explícita para el único intento.</summary>
public interface IRequestClassifier
{
    Task<Result<RequestClassification>> ClassifyAsync(RequestClassificationInput input,
        Func<CancellationToken, Task<RequestClassificationPermit?>> beforeProviderAttempt, CancellationToken ct);
}
