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
        // Lo que pudo quedar publicado en Meta, marcado o no: la deprecación no cambia State, así que un deprecado sigue Published, y
        // el Flow de una publicación que falló o se descartó después de pedir publicarlo también se retira (225).
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId
                && ids.Contains(row.VersionId)
                && row.MetaFlowId != null
                && (row.State == WhatsAppFlowBindingState.Published
                    || (row.State == WhatsAppFlowBindingState.Failed
                        && (row.Step == WhatsAppFlowPublicationStep.Publish || row.Step == WhatsAppFlowPublicationStep.Verify))))
            .Select(row => new WhatsAppFlowRetirementRow(row.Id, row.VersionId, row.DeprecationState, row.DeprecatedAtUtc))
            .ToListAsync(ct);
    }

    public Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementCheckDueAsync(
        DateTime nowUtc,
        int limit,
        CancellationToken ct) =>
        ListRetirementCheckDueAsync(nowUtc, limit, includeDeferred: false, ct);

    public async Task<IReadOnlyList<WhatsAppFlowRetirementCheckRow>> ListRetirementCheckDueAsync(
        DateTime nowUtc,
        int limit,
        bool includeDeferred,
        CancellationToken ct)
    {
        if (limit <= 0) return [];
        var tenantId = tenantContext.RequiredTenantId;
        // Repite las condiciones del índice parcial IX_WhatsAppFlowBindings_DeprecationDue (publicado y sin deprecar) para que lo use en
        // lo publicado. El Flow de una publicación que falló o se descartó después de pedir publicarlo (225) va por el índice de la
        // organización: son pocos, y pudieron quedar publicados en Meta.
        return await context.Set<WhatsAppFlowBinding>().AsNoTracking()
            .Where(row => row.TenantId == tenantId
                && ((row.State == WhatsAppFlowBindingState.Published && row.DeprecatedAtUtc == null)
                    || (row.State == WhatsAppFlowBindingState.Failed
                        && (row.Step == WhatsAppFlowPublicationStep.Publish || row.Step == WhatsAppFlowPublicationStep.Verify)))
                && row.DeprecationState == null
                && row.MetaFlowId != null
                && (includeDeferred || row.DeprecationNextCheckAtUtc == null || row.DeprecationNextCheckAtUtc <= nowUtc))
            .OrderBy(row => row.DeprecationNextCheckAtUtc != null)
            .ThenBy(row => row.DeprecationNextCheckAtUtc)
            .ThenBy(row => row.Id)
            .Take(limit)
            .Select(row => new WhatsAppFlowRetirementCheckRow(row.Id, row.VersionId))
            .ToListAsync(ct);
    }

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
