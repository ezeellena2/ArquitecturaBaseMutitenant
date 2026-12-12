using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormApprovalRepository(ApplicationDbContext context, ITenantContext tenant) : IFormApprovalRepository
{
    public void Add(FormApprovalTask task)
    {
        context.RequireTransaction();
        context.Set<FormApprovalTask>().Add(task);
    }

    public Task<FormApprovalTask?> LockLatestAsync(Guid definitionId, Guid recordId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<FormApprovalTask>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormApprovalTasks"
            WHERE "TenantId" = {tenantId} AND "DefinitionId" = {definitionId} AND "RecordId" = {recordId}
            ORDER BY "RequestedAtUtc" DESC, "Id" DESC LIMIT 1
            FOR NO KEY UPDATE
            """).SingleOrDefaultAsync(ct);
    }
}
