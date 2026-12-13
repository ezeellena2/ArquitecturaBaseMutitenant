using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormDocumentRetentionRepository(ApplicationDbContext context, ITenantContext tenant)
    : IFormDocumentRetentionRepository
{
    private const int BatchSize = 100;

    public async Task<IReadOnlyList<Guid>> ListDueTenantIdsAsync(DateTime nowUtc, CancellationToken ct)
    {
        var defaults = FormDocumentLimits.Defaults;
        var maxima = FormDocumentLimits.Maximums;
        var minima = FormDocumentLimits.Minimums;
        return await context.Database.SqlQuery<Guid>($"""
            SELECT tenant.list_organizations_with_due_form_documents({nowUtc}, {defaults.ProposedExpiryDays},
                {defaults.DiscardedRetentionDays}, {maxima.ProposedExpiryDays}, {maxima.DiscardedRetentionDays},
                {minima.ProposedExpiryDays}, {minima.DiscardedRetentionDays}) AS "Value"
            """).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FormDocumentRetentionRow>> ListDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc,
        CancellationToken ct) =>
        await Documents().AsNoTracking().Where(row => row.State == FormDocumentState.Proposed && row.ExpiresAtUtc <= proposedBeforeUtc
                || (row.State == FormDocumentState.Discarded || row.State == FormDocumentState.Unclassified) && row.RecordId == null && row.DeleteAtUtc <= discardedBeforeUtc)
            .OrderBy(row => row.State == FormDocumentState.Proposed ? row.ExpiresAtUtc : row.DeleteAtUtc)
            .ThenBy(row => row.FileId).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new FormDocumentRetentionRow(row.Id, row.State != FormDocumentState.Proposed)).ToListAsync(ct);

    public async Task<Guid?> DeleteDueAsync(Guid id, DateTime discardedBeforeUtc, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var fileIds = await context.Database.SqlQuery<Guid>($"""
            DELETE FROM tenant."FormDocuments" WHERE "TenantId" = {tenantId} AND "Id" = {id} AND "State" IN ('Discarded', 'Unclassified')
                AND "RecordId" IS NULL AND "DeleteAtUtc" <= {discardedBeforeUtc} RETURNING "FileId" AS "Value"
            """).ToListAsync(ct);
        return fileIds.Count == 0 ? null : fileIds.Single();
    }

    private IQueryable<FormDocument> Documents() =>
        context.Set<FormDocument>().Where(row => row.TenantId == tenant.RequiredTenantId);
}
