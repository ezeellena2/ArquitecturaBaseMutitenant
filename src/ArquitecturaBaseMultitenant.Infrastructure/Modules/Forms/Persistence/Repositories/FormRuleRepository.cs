using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormRuleRepository(ApplicationDbContext context, ITenantContext tenantContext) : IFormRuleRepository
{
    public Task<FormRuleSet?> FindByIdAsync(Guid ruleSetId, CancellationToken ct) =>
        Rules().SingleOrDefaultAsync(rules => rules.Id == ruleSetId, ct);

    public Task<FormRuleSet?> FindCurrentAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var currentId = context.Set<FormDefinitionState>().AsNoTracking().Where(state => state.TenantId == tenantId
            && state.DefinitionId == definitionId).Select(state => state.ActiveRuleSetId);
        return Rules().SingleOrDefaultAsync(rules => rules.DefinitionId == definitionId && currentId.Contains(rules.Id), ct);
    }

    public Task<FormRuleSet?> FindRevisionAsync(Guid definitionId, int revision, CancellationToken ct) =>
        Rules().SingleOrDefaultAsync(rules => rules.DefinitionId == definitionId && rules.Revision == revision, ct);

    public Task<PagedResult<FormRuleRevisionRow>> ListRevisionsAsync(Guid definitionId, PagedRequest request, CancellationToken ct) =>
        Rules().Where(rules => rules.DefinitionId == definitionId).OrderByDescending(rules => rules.Revision)
            .Select(rules => new FormRuleRevisionRow(rules.Revision, rules.CreatedAtUtc, rules.CreatedByUserId))
            .ToPagedResultAsync(request, ct);

    public void Add(FormRuleSet ruleSet) => context.Set<FormRuleSet>().Add(ruleSet);

    private IQueryable<FormRuleSet> Rules() => context.Set<FormRuleSet>().AsNoTracking()
        .Where(rules => rules.TenantId == tenantContext.RequiredTenantId);
}
