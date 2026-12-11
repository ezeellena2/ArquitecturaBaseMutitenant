using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormEntryService
{
    Task<Result<PagedResult<FormEntryListItemResponse>>> ListAsync(ListFormEntriesRequest request, CancellationToken ct);

    Task<Result<FormEntryResponse>> GetEntryAsync(Guid formId, CancellationToken ct);
    Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid fieldId,
        FormEntryOptionsRequest request, CancellationToken ct);
}
