using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationCredentialExpiryService
{
    Task<Result<int>> NotifyAsync(CancellationToken cancellationToken);
}
