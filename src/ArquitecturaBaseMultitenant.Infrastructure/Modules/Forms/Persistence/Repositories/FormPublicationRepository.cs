using ArquitecturaBaseMultitenant.Application.Models.Messaging;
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
    public async Task<FormPublicationWorkRow?> FindReadyAsync(Guid publicationId, DateTime nowUtc, CancellationToken ct)
    {
        var work = await ReadyWorks(nowUtc, checkDueBeforeUtc: nowUtc)
            .SingleOrDefaultAsync(row => row.Id == publicationId, ct);
        return work is null ? null : ToWorkRow(work);
    }

    public async Task<IReadOnlyList<RecoveryPosition>> ListRescuableAsync(DateTime nowUtc, DateTime readyBeforeUtc, RecoveryPosition? after, int take, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(take, 1);
        var ready = ReadyWorks(nowUtc, checkDueBeforeUtc: readyBeforeUtc)
            .Where(work => !DispatchFunctions.HasWorkSignal(FormsModule.PublicationQueue, work.Id));
        if (after is not null)
        {
            ready = ready.Where(work => (work.NextCheckAtUtc ?? DateTime.MinValue) > after.ReadyAtUtc
                || ((work.NextCheckAtUtc ?? DateTime.MinValue) == after.ReadyAtUtc && work.Id.CompareTo(after.Id) > 0));
        }

        return await ready.OrderBy(work => work.NextCheckAtUtc ?? DateTime.MinValue)
            .ThenBy(work => work.Id).Take(take)
            .Select(work => new RecoveryPosition(work.Id, work.NextCheckAtUtc ?? DateTime.MinValue, false))
            .ToArrayAsync(ct);
    }

    private IQueryable<FormPublicationWork> OpenWorks(DateTime nowUtc) =>
        context.Set<FormPublicationWork>().AsNoTracking()
            .Where(work => work.TenantId == tenantContext.RequiredTenantId
                && (work.Status == FormPublicationWorkStatus.Pending
                    || (work.Status == FormPublicationWorkStatus.Running && work.LeaseExpiresAtUtc <= nowUtc)));

    public Task<Guid?> LastOpenWorkIdAsync(DateTime activatedAtUtc, CancellationToken ct) =>
        OpenWorks(activatedAtUtc).OrderByDescending(work => work.Id).Select(work => (Guid?)work.Id).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FormPublicationOpenWorkRow>> ListOpenWorkPageAsync(DateTime activatedAtUtc, Guid after, Guid through,
        int take, CancellationToken ct) =>
        await OpenWorks(activatedAtUtc)
            .Where(work => work.Id.CompareTo(after) > 0 && work.Id.CompareTo(through) <= 0)
            .OrderBy(work => work.Id).Take(take)
            .Select(work => new FormPublicationOpenWorkRow(
                work.Id,
                work.Status == FormPublicationWorkStatus.Pending ? work.NextCheckAtUtc : null))
            .ToArrayAsync(ct);

    /// <summary>
    /// Las publicaciones listas para tomar de una organización con <c>forms</c> habilitado: pendientes con el chequeo vencido a
    /// <paramref name="checkDueBeforeUtc"/>, o en curso con el lease vencido. <see cref="ClaimWorkAsync"/> repite en SQL el criterio
    /// de estado y vencimiento, porque bloquea la fila con <c>FOR UPDATE SKIP LOCKED</c>.
    /// </summary>
    internal IQueryable<FormPublicationWork> ReadyWorks(DateTime nowUtc, DateTime checkDueBeforeUtc)
    {
        var enabledTenants = EnabledFormsTenants(nowUtc);
        return context.Set<FormPublicationWork>().AsNoTracking()
            .Where(work => enabledTenants.Contains(work.TenantId)
                && ((work.Status == FormPublicationWorkStatus.Pending
                        && (work.NextCheckAtUtc == null || work.NextCheckAtUtc <= checkDueBeforeUtc))
                    || (work.Status == FormPublicationWorkStatus.Running && work.LeaseExpiresAtUtc <= nowUtc)));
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
