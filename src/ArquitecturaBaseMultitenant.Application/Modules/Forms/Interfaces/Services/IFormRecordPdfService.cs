using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRecordPdfService
{
    Task<Result<StoredFileResponse>> OpenAsync(Guid formId, Guid recordId, Guid? documentId, bool own, CancellationToken ct);
}
