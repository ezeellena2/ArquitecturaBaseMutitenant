using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationFeedbackRetentionService
{
    Task<IReadOnlyList<Guid>> ListOrganizationIdsAsync(CancellationToken cancellationToken);

    /// <summary>Borra hasta <paramref name="batchSize"/> comentarios vencidos y devuelve cuántos: menos que los pedidos, no queda otra tanda.</summary>
    Task<Result<int>> PurgeExpiredAsync(int batchSize, CancellationToken cancellationToken);
}
