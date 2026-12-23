using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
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

    public async Task<Guid[]> LockDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var ids = await Candidates(proposedBeforeUtc, discardedBeforeUtc).OrderBy(row => row.Due).ThenBy(row => row.Id)
            .Take(BatchSize).Select(row => row.Id).ToArrayAsync(ct);
        if (ids.Length == 0) return [];

        // Mismo orden que ListBySenderForUpdateAsync durante la baja de cuenta.
        return await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM tenant."FormDocuments"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "Id" = ANY({ids}) AND "RecordId" IS NULL
            ORDER BY "FileId", "Id" FOR UPDATE
            """).ToArrayAsync(ct);
    }

    private IQueryable<Candidate> Candidates(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc)
    {
        var rows = Documents().AsNoTracking().Where(row => row.RecordId == null);
        var proposals = rows.Where(row => row.State == FormDocumentState.Proposed && row.ExpiresAtUtc <= proposedBeforeUtc)
            .OrderBy(row => row.ExpiresAtUtc).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new Candidate { Id = row.Id, Due = row.ExpiresAtUtc!.Value - proposedBeforeUtc });
        var discards = rows.Where(row => (row.State == FormDocumentState.Discarded || row.State == FormDocumentState.Unclassified)
                && row.DeleteAtUtc <= discardedBeforeUtc)
            .OrderBy(row => row.DeleteAtUtc).ThenBy(row => row.Id).Take(BatchSize)
            .Select(row => new Candidate { Id = row.Id, Due = row.DeleteAtUtc!.Value - discardedBeforeUtc });
        return proposals.Concat(discards);
    }

    private sealed record Candidate
    {
        public Guid Id { get; init; }
        public TimeSpan Due { get; init; }
    }

    public async Task<IReadOnlyList<FormDocument>> ListProposalsAsync(Guid[] lockedIds, DateTime proposedBeforeUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        return await Documents().Where(row => lockedIds.Contains(row.Id) && row.RecordId == null
            && row.State == FormDocumentState.Proposed && row.ExpiresAtUtc <= proposedBeforeUtc).ToArrayAsync(ct);
    }

    public async Task<IReadOnlyList<DeletedFormDocumentRow>> DeleteDueAsync(Guid[] lockedIds, DateTime discardedBeforeUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        return await context.Database.SqlQuery<DeletedFormDocumentRow>($"""
            DELETE FROM tenant."FormDocuments" WHERE "TenantId" = {tenant.RequiredTenantId} AND "Id" = ANY({lockedIds})
                AND "State" IN ('Discarded', 'Unclassified') AND "RecordId" IS NULL AND "DeleteAtUtc" <= {discardedBeforeUtc}
            RETURNING "Id", "FileId"
            """).ToArrayAsync(ct);
    }

    private IQueryable<FormDocument> Documents() =>
        context.Set<FormDocument>().Where(row => row.TenantId == tenant.RequiredTenantId);

    public Task<bool> HasDueAsync(DateTime proposedBeforeUtc, DateTime discardedBeforeUtc, CancellationToken ct) =>
        Candidates(proposedBeforeUtc, discardedBeforeUtc).AnyAsync(ct);
}
