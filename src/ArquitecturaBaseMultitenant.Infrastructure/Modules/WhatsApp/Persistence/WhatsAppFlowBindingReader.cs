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
