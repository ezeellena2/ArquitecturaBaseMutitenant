using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRecordVoidService
{
    Task<Result<VersionResponse>> VoidAsync(Guid formId, Guid recordId, FormRecordVoidRequest request, bool own, CancellationToken ct);
}
