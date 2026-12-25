using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationCredentialExpiryService
{
    /// <summary>Avisa hasta <paramref name="batchSize"/> credenciales por vencer y devuelve cuántas: menos que las pedidas, no queda otra tanda.</summary>
    Task<Result<int>> NotifyAsync(int batchSize, CancellationToken cancellationToken);
}
