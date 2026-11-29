using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.AI;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Integrations;

public interface IChatClientFactory
{
    Task<Result<IChatClient>> CreateAsync(CancellationToken cancellationToken);
    Task<Result> ValidateKeyAsync(string key, Guid modelId, CancellationToken cancellationToken);
}
