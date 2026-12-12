using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRecordWorkflowService
{
    Task<Result<FormRecordWorkflowResponse>> GetAsync(Guid formId, Guid recordId,
        FormWorkflowDeliveryHistoryRequest history, CancellationToken ct);
}
