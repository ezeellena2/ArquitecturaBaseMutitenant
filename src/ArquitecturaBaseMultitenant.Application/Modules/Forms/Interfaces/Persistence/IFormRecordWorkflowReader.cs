using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormRecordWorkflowReader
{
    Task<FormRecordWorkflowRow?> FindAsync(Guid formId, Guid recordId, CancellationToken ct);
    Task<CursorResult<FormWorkflowDeliveryEventRow>> ListDeliveryEventsAsync(Guid recordId,
        FormWorkflowDeliveryHistoryRequest request, CancellationToken ct);
}
