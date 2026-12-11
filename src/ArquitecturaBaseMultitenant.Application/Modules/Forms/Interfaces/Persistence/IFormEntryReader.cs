using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;

public interface IFormEntryReader
{
    Task<PagedResult<FormEntryListItemResponse>> ListAsync(Guid memberUserId, ListFormEntriesRequest request, CancellationToken ct);
}
