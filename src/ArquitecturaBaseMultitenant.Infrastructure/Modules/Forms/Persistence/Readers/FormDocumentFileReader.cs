using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormDocumentFileReader(ApplicationDbContext db, ITenantContext tenant, IFormDocumentRetentionPolicy policy, TimeProvider clock) : IFormDocumentFileReader
{
    public async Task<bool> ExistsAsync(Guid documentId, Guid fileId, CancellationToken ct)
    {
        var window = new FormDocumentWindow(await policy.EffectiveDocumentLimitsAsync(ct), clock.GetUtcNow().UtcDateTime);
        return await window.Retained(db.Set<FormDocument>().AsNoTracking())
            .AnyAsync(document => document.TenantId == tenant.RequiredTenantId && document.Id == documentId && document.FileId == fileId, ct);
    }
}
