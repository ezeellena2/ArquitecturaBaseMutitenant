using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;

public interface IFormRuleService
{
    Task<Result<FormRulesResponse>> GetAsync(Guid formId, CancellationToken ct);
    Task<Result<FormRuleRevisionUpdatedResponse>> UpdateAsync(Guid formId, int revision, IReadOnlyList<FormRule>? rules, CancellationToken ct);
    Task<Result<PagedResult<FormRuleRevisionResponse>>> ListRevisionsAsync(Guid formId, FormRulePageRequest page, CancellationToken ct);
    Task<Result<FormRulesResponse>> GetRevisionAsync(Guid formId, int revision, CancellationToken ct);
    Task<Result<PagedResult<FormRuleRoleOptionResponse>>> ListRolesAsync(Guid formId, FormRulePageRequest page, CancellationToken ct);
    Task<Result<PagedResult<FormRuleMemberOptionResponse>>> ListMembersAsync(Guid formId, FormRulePageRequest page, CancellationToken ct);
    Task<Result<PagedResult<FormRuleTemplateOptionResponse>>> ListTemplatesAsync(Guid formId, FormRulePageRequest page, CancellationToken ct);
    Task<Result<PagedResult<FormRuleQuestionOptionResponse>>> ListQuestionOptionsAsync(Guid formId, Guid fieldId, FormRulePageRequest page,
        CancellationToken ct);
}
