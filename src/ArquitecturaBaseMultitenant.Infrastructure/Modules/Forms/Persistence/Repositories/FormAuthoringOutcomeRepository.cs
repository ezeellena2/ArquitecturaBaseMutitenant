using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormAuthoringOutcomeRepository(ApplicationDbContext context, ITenantContext tenant) : IFormAuthoringOutcomeRepository
{
    public Task LockAsync(Guid proposalId, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-authoring", proposalId)], ct);

    public Task<FormAuthoringOutcome?> FindAsync(Guid proposalId, Guid turnId, Guid requester, CancellationToken ct) =>
        Owned(requester).SingleOrDefaultAsync(row => row.Id == proposalId && row.TurnId == turnId, ct);

    public async Task<IReadOnlyList<FormAuthoringOutcomeRow>> ListAsync(Guid requester, IReadOnlyCollection<Guid> proposalIds,
        CancellationToken ct) => proposalIds.Count == 0 ? [] : await Owned(requester)
            .Where(row => proposalIds.Contains(row.Id)).Select(row => new FormAuthoringOutcomeRow(row.Id, row.CreatedId, row.Kind))
            .ToArrayAsync(ct);

    public Task LockCatalogNamesAsync(CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-catalog-authoring-name", "all")], ct);

    public Task<bool> NameExistsAsync(FormAuthoringKind kind, string name, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var pattern = QueryableExtensions.EscapeLike(name.Trim());
        return kind == FormAuthoringKind.Form
            ? context.Set<FormDefinition>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId && !row.IsDeleted
                && EF.Functions.ILike(row.Name, pattern, "\\"), ct)
            : context.Set<FormCatalog>().AsNoTracking().AnyAsync(row => row.TenantId == tenantId
                && EF.Functions.ILike(row.Name, pattern, "\\"), ct);
    }

    public void Add(FormAuthoringOutcome outcome)
    {
        context.RequireTransaction();
        context.Add(outcome);
    }

    private IQueryable<FormAuthoringOutcome> Owned(Guid requester) => context.Set<FormAuthoringOutcome>().AsNoTracking()
        .Where(row => row.TenantId == tenant.RequiredTenantId && row.RequestedByUserId == requester);
}
