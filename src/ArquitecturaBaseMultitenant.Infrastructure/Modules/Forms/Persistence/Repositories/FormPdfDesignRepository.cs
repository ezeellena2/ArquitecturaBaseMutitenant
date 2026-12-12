using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormPdfDesignRepository(ApplicationDbContext db, ITenantContext tenant) : IFormPdfDesignRepository
{
    public Task<FormPdfDesignRevision?> FindCurrentAsync(Guid formId, CancellationToken ct)
    {
        var currentIds = db.Set<FormDefinitionState>().Where(state => state.TenantId == tenant.RequiredTenantId
            && state.DefinitionId == formId).Select(state => state.ActivePdfDesignId);
        return Designs(formId).SingleOrDefaultAsync(design => currentIds.Contains(design.Id), ct);
    }

    public Task<FormPdfDesignRevision?> FindDefaultAsync(Guid formId, CancellationToken ct) =>
        Designs(formId).SingleOrDefaultAsync(design => design.Revision == 0, ct);

    public Task LockDefaultAsync(Guid formId, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "forms-pdf-default", formId)], ct);

    public void Add(FormPdfDesignRevision revision) => db.Add(revision);

    private IQueryable<FormPdfDesignRevision> Designs(Guid formId) => db.Set<FormPdfDesignRevision>().AsNoTracking()
        .Where(design => design.TenantId == tenant.RequiredTenantId && design.DefinitionId == formId);
}
