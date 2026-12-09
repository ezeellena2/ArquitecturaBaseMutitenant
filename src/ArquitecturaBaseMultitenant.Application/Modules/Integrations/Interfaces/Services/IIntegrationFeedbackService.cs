using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Services;

public interface IIntegrationFeedbackService
{
    Task<Result> SubmitAsync(SubmitIntegrationFeedbackRequest request, CancellationToken cancellationToken);

    Task<Result<PagedResult<IntegrationFeedbackRow>>> ListAsync(Guid credentialId, ListIntegrationFeedbackRequest request,
        CancellationToken cancellationToken);
}
