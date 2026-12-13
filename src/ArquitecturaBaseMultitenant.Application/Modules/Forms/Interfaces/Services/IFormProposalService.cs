using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormProposalService
{
    Task<Result<FormDetailResponse>> CreateFormAsync(CreateFormAuthoringRequest request, CancellationToken ct);
    Task<Result<FormCatalogResponse>> CreateCatalogAsync(CreateFormAuthoringRequest request, CancellationToken ct);
}
