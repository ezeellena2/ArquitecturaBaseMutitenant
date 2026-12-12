using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRuleProposalService
{
    Task<Result<FormRuleProposalResponse>> ProposeAsync(Guid formId, string? text, CancellationToken ct);
}
