using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Readers;

internal sealed class FormPublishedDocumentRereadReader(ApplicationDbContext db, ITenantContext tenant) : IFormPublishedDocumentRereadReader
{
    public Task<bool> HasDocumentsAsync(Guid definitionId, CancellationToken ct) => Pending(definitionId).AnyAsync(ct);

    public async Task<IReadOnlyList<Guid>> ListPendingAsync(Guid definitionId, Guid? after, int take, CancellationToken ct)
    {
        var pending = Pending(definitionId);
        if (after is { } cursor) pending = pending.Where(document => document.Id.CompareTo(cursor) > 0);
        return await pending.OrderBy(document => document.Id).Select(document => document.Id).Take(take).ToArrayAsync(ct);
    }

    private IQueryable<FormDocument> Pending(Guid definitionId) => db.Set<FormDocument>().AsNoTracking()
        .Where(document => document.TenantId == tenant.RequiredTenantId && document.BuiltDefinitionId == definitionId
            && document.State == FormDocumentState.Unclassified && document.ExtractionOperationId == null && document.AuthoringProposal != null);
}
