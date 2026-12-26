using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppFlowBindingReader(
    ApplicationDbContext context,
    ITenantContext tenantContext) : IWhatsAppFlowBindingReader
{
    public async Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByPublicationAsync(Guid publicationId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return await Project(context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.PublicationId == publicationId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowBindingRow>> ListByVersionAsync(Guid versionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return await Project(context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.VersionId == versionId))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlySet<string>> ListPublishedWabaIdsAsync(Guid versionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        var wabas = await context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId
                && row.VersionId == versionId
                && row.State == WhatsAppFlowBindingState.Published)
            .Select(row => row.WabaId)
            .ToListAsync(ct);
        return wabas.ToHashSet(StringComparer.Ordinal);
    }

    public async Task<IReadOnlySet<Guid>> ListPublishedVersionIdsAsync(IReadOnlyCollection<Guid> versionIds, string wabaId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0 || string.IsNullOrWhiteSpace(wabaId))
        {
            return new HashSet<Guid>();
        }

        var tenantId = tenantContext.RequiredTenantId;
        var ids = await context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId
                && row.WabaId == wabaId
                && row.State == WhatsAppFlowBindingState.Published
                && versionIds.Contains(row.VersionId))
            .Select(row => row.VersionId)
            .ToListAsync(ct);
        return ids.ToHashSet();
    }

    public Task<WhatsAppFlowBindingRow?> FindPublishedAsync(Guid versionId, string wabaId, CancellationToken ct)
    {
        if (versionId == Guid.Empty || string.IsNullOrWhiteSpace(wabaId))
        {
            return Task.FromResult<WhatsAppFlowBindingRow?>(null);
        }

        var tenantId = tenantContext.RequiredTenantId;
        // FOR SHARE: la reserva de la deprecación toma el binding FOR UPDATE para comprobar que no queden sesiones; así espera a la que
        // se está mandando, y si ya lo marcó, esta lectura lo ve marcado y no manda.
        return Project(context.Set<WhatsAppFlowBinding>().FromSqlInterpolated($"""
                SELECT * FROM tenant."WhatsAppFlowBindings"
                WHERE "TenantId" = {tenantId} AND "VersionId" = {versionId} AND "WabaId" = {wabaId}
                  AND "State" = 'Published' AND "DeprecationState" IS NULL
                FOR SHARE
                """).AsNoTracking())
            .SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowRetirementRow>> ListRetirementAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        Guid[] ids = [.. versionIds.Distinct()];
        if (ids.Length == 0) return [];
        // Marcado o no: la deprecación no cambia State, así que un deprecado sigue Published.
        return await MayBePublished().Where(row => ids.Contains(row.VersionId))
            .Select(row => new WhatsAppFlowRetirementRow(row.Id, row.VersionId, row.DeprecationState, row.DeprecatedAtUtc))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementPageAsync(Guid? after, int limit, CancellationToken ct)
    {
        if (limit <= 0) return [];
        var open = MayBePublished().Where(row => row.DeprecationState == null
            || row.DeprecationState == WhatsAppFlowDeprecationState.Pending || row.DeprecationState == WhatsAppFlowDeprecationState.Uncertain);
        if (after is { } last) open = open.Where(row => row.Id.CompareTo(last) > 0);
        return await Check(open.OrderBy(row => row.Id).Take(limit)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListUnmarkedAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        Guid[] ids = [.. versionIds.Distinct()];
        if (ids.Length == 0) return [];
        return await Check(MayBePublished().Where(row => ids.Contains(row.VersionId) && row.DeprecationState == null)).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> ListOrganizationsWithOpenDeprecationAsync(Guid? after, int limit, CancellationToken ct) =>
        await context.Database.SqlQuery<Guid>(
            $"""SELECT id AS "Value" FROM tenant.list_whatsapp_organizations_with_open_flow_deprecations({after}, {limit}) AS id""").ToArrayAsync(ct);

    /// <summary>
    /// Lo que pudo quedar publicado en Meta (<see cref="WhatsAppFlowBinding.MayBePublishedInMeta"/>): lo publicado, y el Flow de una
    /// publicación que falló o se descartó después de pedir publicarlo (225).
    /// </summary>
    private IQueryable<WhatsAppFlowBinding> MayBePublished()
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.MetaFlowId != null
                && (row.State == WhatsAppFlowBindingState.Published
                    || (row.State == WhatsAppFlowBindingState.Failed
                        && (row.Step == WhatsAppFlowPublicationStep.Publish || row.Step == WhatsAppFlowPublicationStep.Verify))));
    }

    private static IQueryable<WhatsAppFlowRetirementCheckRow> Check(IQueryable<WhatsAppFlowBinding> rows) =>
        rows.Select(row => new WhatsAppFlowRetirementCheckRow(row.Id, row.VersionId, row.DeprecationState, row.DeprecationNextCheckAtUtc));

    public Task<WhatsAppFlowBindingRow?> FindByIdAsync(Guid bindingId, CancellationToken ct)
    {
        if (bindingId == Guid.Empty)
        {
            return Task.FromResult<WhatsAppFlowBindingRow?>(null);
        }

        var tenantId = tenantContext.RequiredTenantId;
        return Project(context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.Id == bindingId))
            .SingleOrDefaultAsync(ct);
    }

    private static IQueryable<WhatsAppFlowBindingRow> Project(IQueryable<WhatsAppFlowBinding> query) =>
        query.OrderBy(row => row.WabaId)
            .ThenBy(row => row.Id)
            .Select(row => new WhatsAppFlowBindingRow(
                row.Id,
                row.PublicationId,
                row.VersionId,
                row.WabaId,
                row.MetaFlowId,
                row.FlowName,
                row.Step,
                row.State,
                row.Profile,
                row.FlowJsonHash,
                row.FieldMap,
                row.ErrorCode));
}
