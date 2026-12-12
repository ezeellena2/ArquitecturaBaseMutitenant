using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRecordHistoryService
{
    Task<Result<PagedResult<FormRecordHistoryResponse>>> ListAsync(Guid formId, Guid recordId, FormRecordHistoryRequest request,
        bool own, CancellationToken ct);
}
