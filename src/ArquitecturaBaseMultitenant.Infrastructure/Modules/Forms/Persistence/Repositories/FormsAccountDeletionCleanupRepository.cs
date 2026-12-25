using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

internal sealed class FormsAccountDeletionCleanupRepository(ApplicationDbContext db, ITenantContext tenant)
    : IFormsAccountDeletionCleanupRepository
{
    public void RequireTransaction() => db.RequireTransaction();

    public async Task<IReadOnlyList<Guid>> ListOrganizationIdsWithLocationsAsync(Guid userId, CancellationToken ct) =>
        await db.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_form_organizations_with_account_locations({userId}) AS id""").ToArrayAsync(ct);

    public async Task<IReadOnlyList<FormRecord>> ListRecordsInvolvingUserForUpdateAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        var rows = await db.Set<FormRecord>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormRecords"
            WHERE "TenantId" = {tenantId} AND ("RespondentUserId" = {userId} OR "LocationAccountId" = {userId})
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var row in rows)
        {
            if (db.Entry(row).State == EntityState.Unchanged)
            {
                await db.Entry(row).ReloadAsync(ct);
            }
        }

        return rows;
    }

    public async Task<IReadOnlyList<FormActionRecipient>> ListWorkflowRecipientsForDeletionAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        var rows = await db.Set<FormActionRecipient>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormActionRecipients"
            WHERE "TenantId" = {tenantId} AND ("UserId" = {userId} OR "LocationAccountId" = {userId})
            ORDER BY "Id" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var row in rows)
            if (db.Entry(row).State == EntityState.Unchanged)
                await db.Entry(row).ReloadAsync(ct);
        return rows;
    }

    public async Task<IReadOnlyList<FormWorkLease>> ListWorkLeasesAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<FormWorkLease>()
            .Where(lease => lease.TenantId == tenantId && lease.UserId == userId)
            .ToArrayAsync(ct);
    }

    public async Task ClearRowMemberLabelsAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return;
        var tenantId = tenant.RequiredTenantId;

        var catalogIds = db.Set<FormCatalog>()
            .Where(catalog => catalog.TenantId == tenantId && catalog.Source == FormCatalogSource.Members)
            .Select(catalog => (Guid?)catalog.Id);
        var memberIds = db.Set<Member>()
            .Where(member => member.TenantId == tenantId && member.UserId == userId)
            .Select(member => (Guid?)member.Id);

        await db.Set<FormRecordRowValue>()
            .Where(value => value.TenantId == tenantId && ((value.ChoiceLabel != null && value.ChoiceLabel != "") || value.ChoiceDetail != null)
                && catalogIds.Contains(value.CatalogId) && memberIds.Contains(value.ChoiceId))
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(value => value.ChoiceLabel, string.Empty)
                .SetProperty(value => value.ChoiceDetail, (string?)null), ct);
    }

    public async Task ClearAuthoringRequesterAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return;
        var tenantId = tenant.RequiredTenantId;
        var outcomes = await db.Set<FormAuthoringOutcome>().FromSqlInterpolated($"""
            SELECT * FROM tenant."FormAuthoringOutcomes"
            WHERE "TenantId" = {tenantId} AND "RequestedByUserId" = {userId}
            ORDER BY "ProposalId" FOR UPDATE
            """).ToArrayAsync(ct);
        foreach (var outcome in outcomes) outcome.ClearRequester();
    }

    public async Task RemoveUserLocationsAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return;
        var tenantId = tenant.RequiredTenantId;
        var records = db.Set<FormRecord>().Where(record => record.TenantId == tenantId
            && (record.LocationAccountId == userId || (record.LocationAccountId == null && record.RespondentUserId == userId)));
        await db.Set<FormRecordValue>().Where(value => value.TenantId == tenantId && value.Type == FormQuestionType.Location
            && records.Any(record => record.Id == value.RecordId)).ExecuteDeleteAsync(ct);
    }

    public void RemoveWorkLeases(IEnumerable<FormWorkLease> leases) => db.RemoveRange(leases);

    public async Task<IReadOnlyList<FormDashboardSettings>> ListDashboardSettingsAsync(Guid userId, CancellationToken ct)
    {
        db.RequireTransaction();
        if (userId == Guid.Empty) return [];
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<FormDashboardSettings>()
            .Where(settings => settings.TenantId == tenantId && settings.UserId == userId)
            .ToArrayAsync(ct);
    }

    public void RemoveDashboardSettings(IEnumerable<FormDashboardSettings> settings) => db.RemoveRange(settings);
}
