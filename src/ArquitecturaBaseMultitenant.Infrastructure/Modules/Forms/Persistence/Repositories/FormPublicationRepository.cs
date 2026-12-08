using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>
/// Persistencia de versiones selladas, publicaciones, descubrimiento con <c>FOR UPDATE SKIP LOCKED</c> en
/// <c>platform.FormPublicationWorks</c> y contadores por organización en <c>platform.FormMetaCallCounters</c> (E14, B5).
/// </summary>
internal sealed class FormPublicationRepository(
    ApplicationDbContext context,
    ITenantContext tenantContext,
    IOptions<FormsOptions> options) : IFormPublicationRepository
{
    public async Task<IReadOnlyList<FormPublicationWorkRow>> ListReadyAsync(DateTime nowUtc, int take, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        var enabledTenants = EnabledFormsTenants(nowUtc);

        var rows = await context.Set<FormPublicationWork>().AsNoTracking()
            .Where(work => enabledTenants.Contains(work.TenantId)
                && ((work.Status == FormPublicationWorkStatus.Pending
                        && (work.NextCheckAtUtc == null || work.NextCheckAtUtc <= nowUtc))
                    || (work.Status == FormPublicationWorkStatus.Running && work.LeaseExpiresAtUtc <= nowUtc)))
            .OrderBy(work => work.NextCheckAtUtc ?? DateTime.MinValue)
            .ThenBy(work => work.Id)
            .Take(take)
            .ToListAsync(ct);

        return [.. rows.Select(ToWorkRow)];
    }

    public async Task<FormPublicationWorkRow?> FindReadyAsync(Guid publicationId, DateTime nowUtc, CancellationToken ct)
    {
        var enabledTenants = EnabledFormsTenants(nowUtc);
        var work = await context.Set<FormPublicationWork>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == publicationId
                && enabledTenants.Contains(row.TenantId)
                && ((row.Status == FormPublicationWorkStatus.Pending
                        && (row.NextCheckAtUtc == null || row.NextCheckAtUtc <= nowUtc))
                    || (row.Status == FormPublicationWorkStatus.Running && row.LeaseExpiresAtUtc <= nowUtc)), ct);
        return work is null ? null : ToWorkRow(work);
    }

    public async Task<IReadOnlyList<Guid>> ListRescuableIdsAsync(DateTime nowUtc, DateTime readyBeforeUtc, int take, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        var enabledTenants = EnabledFormsTenants(nowUtc);
        return await context.Set<FormPublicationWork>().AsNoTracking()
            .Where(work => enabledTenants.Contains(work.TenantId)
                && ((work.Status == FormPublicationWorkStatus.Pending
                        && (work.NextCheckAtUtc == null || work.NextCheckAtUtc <= readyBeforeUtc))
                    || (work.Status == FormPublicationWorkStatus.Running && work.LeaseExpiresAtUtc <= nowUtc)))
            .OrderBy(work => work.NextCheckAtUtc ?? DateTime.MinValue)
            .ThenBy(work => work.Id)
            .Take(take)
            .Select(work => work.Id)
            .ToArrayAsync(ct);
    }

    private IQueryable<Guid> EnabledFormsTenants(DateTime nowUtc) =>
        context.Set<TenantFeature>().AsNoTracking()
            .Where(feature => feature.FeatureKey == "forms"
                && feature.Enabled
                && (feature.ExpiresAtUtc == null || nowUtc < feature.ExpiresAtUtc))
            .Select(feature => feature.TenantId);

    private static FormPublicationWorkRow ToWorkRow(FormPublicationWork work) =>
        new(
            work.Id,
            new ExecutionActor(work.ActorUserId, Access.Business, work.TenantId, work.Culture, work.TimeZoneId)
            {
                TenantKind = TenantKind.Business,
            });

    public async Task<FormPublicationWork?> ClaimWorkAsync(Guid publicationId, DateTime nowUtc, CancellationToken ct)
    {
        context.RequireTransaction();
        var work = await context.Set<FormPublicationWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."FormPublicationWorks"
            WHERE "Id" = {publicationId}
              AND (("Status" = 'Pending' AND ("NextCheckAtUtc" IS NULL OR "NextCheckAtUtc" <= {nowUtc}))
                   OR ("Status" = 'Running' AND "LeaseExpiresAtUtc" <= {nowUtc}))
            FOR UPDATE SKIP LOCKED
            """).SingleOrDefaultAsync(ct);
        if (work is null) return null;
        if (context.Entry(work).State == EntityState.Unchanged) await context.Entry(work).ReloadAsync(ct);
        return work.Claim(nowUtc, options.Value.PublicationLeaseDuration) ? work : null;
    }

    public async Task<DateTime?> RenewWorkAsync(Guid publicationId, DateTime leaseExpiresAtUtc, DateTime nowUtc, CancellationToken ct)
    {
        var work = await GetWorkForUpdateAsync(publicationId, ct);
        return work is not null && work.Renew(leaseExpiresAtUtc, nowUtc, options.Value.PublicationLeaseDuration)
            ? work.LeaseExpiresAtUtc
            : null;
    }

    public async Task<FormPublicationWork?> GetWorkForUpdateAsync(Guid publicationId, CancellationToken ct)
    {
        context.RequireTransaction();
        var work = await context.Set<FormPublicationWork>().FromSqlInterpolated($"""
            SELECT * FROM platform."FormPublicationWorks"
            WHERE "Id" = {publicationId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (work is not null && context.Entry(work).State == EntityState.Unchanged)
        {
            await context.Entry(work).ReloadAsync(ct);
        }

        return work;
    }

    public async Task<FormDefinitionState?> LockStateAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var state = await context.Set<FormDefinitionState>().FromSqlInterpolated($"""
            SELECT * FROM tenant."FormDefinitionStates"
            WHERE "TenantId" = {tenantId} AND "DefinitionId" = {formId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (state is not null && context.Entry(state).State == EntityState.Unchanged)
        {
            await context.Entry(state).ReloadAsync(ct);
        }

        return state;
    }

    public Task<FormDefinition?> GetDefinitionSnapshotAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormDefinition>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == formId, ct);
    }

    public Task<FormVersion?> GetVersionAsync(Guid formId, Guid versionId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormVersion>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.DefinitionId == formId && row.Id == versionId, ct);
    }

    public async Task<int> GetLastVersionNumberAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormVersion>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.DefinitionId == formId)
            .Select(row => (int?)row.Number)
            .MaxAsync(ct) ?? 0;
    }

    public Task<Guid?> FindOpenIdAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormPublication>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.DefinitionId == formId
                && row.State != FormPublicationState.Published && row.State != FormPublicationState.Failed)
            .Select(row => (Guid?)row.Id)
            .SingleOrDefaultAsync(ct);
    }

    public async Task<FormPublication?> GetByIdAsync(Guid formId, Guid publicationId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var row = await context.Set<FormPublication>()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.DefinitionId == formId && item.Id == publicationId, ct);
        if (row is not null && context.Entry(row).State == EntityState.Unchanged)
        {
            await context.Entry(row).ReloadAsync(ct);
        }

        return row;
    }

    public Task<Guid?> FindFormIdByPublicationIdAsync(Guid publicationId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormPublication>().AsNoTracking()
            .Where(item => item.TenantId == tenantId && item.Id == publicationId)
            .Select(item => (Guid?)item.DefinitionId)
            .SingleOrDefaultAsync(ct);
    }

    public void AddVersion(FormVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        _ = RequireTenant();
        context.Set<FormVersion>().Add(version);
    }

    public void Add(FormPublication publication)
    {
        ArgumentNullException.ThrowIfNull(publication);
        _ = RequireTenant();
        context.Set<FormPublication>().Add(publication);
    }

    public void AddWork(FormPublicationWork work)
    {
        ArgumentNullException.ThrowIfNull(work);
        context.RequireTransaction();
        context.Set<FormPublicationWork>().Add(work);
    }

    public async Task<bool> TryIncrementMetaCallCounterAsync(Guid tenantId, DateTime minuteUtc, DateTime cleanupBeforeUtc,
        int limit, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM platform."FormMetaCallCounters"
            WHERE "TenantId" = {tenantId} AND "MinuteUtc" < {cleanupBeforeUtc}
            """, ct);

        var updated = await context.Database.SqlQuery<int>($"""
            INSERT INTO platform."FormMetaCallCounters" ("TenantId", "MinuteUtc", "Count")
            VALUES ({tenantId}, {minuteUtc}, 1)
            ON CONFLICT ("TenantId", "MinuteUtc")
            DO UPDATE SET "Count" = platform."FormMetaCallCounters"."Count" + 1
            WHERE platform."FormMetaCallCounters"."Count" < {limit}
            RETURNING "Count" AS "Value"
            """).ToListAsync(ct);

        return updated.Count > 0;
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
