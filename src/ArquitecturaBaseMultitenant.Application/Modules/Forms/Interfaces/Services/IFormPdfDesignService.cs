using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormPdfDesignService
{
    Task<Result<FormPdfDesignResponse>> GetAsync(Guid formId, CancellationToken ct);
    Task<Result<FormRuleRevisionUpdatedResponse>> UpdateAsync(Guid formId, int revision, FormPdfDesign? design, CancellationToken ct);
    Task<Result<StoredFileResponse>> PreviewAsync(Guid formId, FormPdfDesign? design, CancellationToken ct);
}
