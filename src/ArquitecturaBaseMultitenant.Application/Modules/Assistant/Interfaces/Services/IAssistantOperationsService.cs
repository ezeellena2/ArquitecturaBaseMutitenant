using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;

public interface IAssistantOperationsService
{
    Task<Result<AssistantOperationsResponse>> GetAsync(CancellationToken ct);
    Task<Result<AssistantOperationsResponse>> UpdateAsync(UpdateAssistantOperationsRequest request, CancellationToken ct);
}
