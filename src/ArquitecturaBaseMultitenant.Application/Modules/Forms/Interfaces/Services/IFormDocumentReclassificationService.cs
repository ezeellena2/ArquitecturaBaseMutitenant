using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormDocumentReclassificationService
{
    Task<Result<VersionResponse>> ReclassifyAsync(Guid id, Guid formId, uint version, CancellationToken ct);
}
