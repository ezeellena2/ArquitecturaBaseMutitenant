using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormTemplateUsageRepository(ApplicationDbContext db, ITenantContext tenant) : IFormTemplateUsageRepository
{
    public Task LockAsync(Guid templateId, CancellationToken ct) =>
        db.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "form-template-use", templateId)], ct);

    public Task<bool> HasOrganizationUseAsync(Guid templateId, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<FormDefinition>().IgnoreQueryFilters(["SoftDelete"]).AsNoTracking()
            .AnyAsync(form => form.TenantId == tenantId && form.SourceTemplateId == templateId, ct);
    }

    public Task IncrementAsync(Guid templateId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO platform."FormTemplateUsages" ("TemplateId", "UsedByCount")
            VALUES ({templateId}, 1)
            ON CONFLICT ("TemplateId") DO UPDATE SET "UsedByCount" = "FormTemplateUsages"."UsedByCount" + 1
            """, ct);
}
