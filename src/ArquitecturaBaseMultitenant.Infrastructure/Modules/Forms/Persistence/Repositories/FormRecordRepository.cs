using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>Persistencia de respuestas numeradas y bloqueo exclusivo sobre <c>FormDefinitionStates</c> al emitir números (E14, §6.7 y T7).</summary>
internal sealed class FormRecordRepository(ApplicationDbContext context, ITenantContext tenantContext) : IFormRecordRepository
{
    public async Task<FormDefinitionState?> LockStateAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var state = await context.Set<FormDefinitionState>().FromSqlInterpolated($"""
            SELECT * FROM tenant."FormDefinitionStates"
            WHERE "TenantId" = {tenantId} AND "DefinitionId" = {definitionId}
            FOR UPDATE
            """).SingleOrDefaultAsync(ct);
        if (state is not null && context.Entry(state).State == EntityState.Unchanged)
        {
            await context.Entry(state).ReloadAsync(ct);
        }

        return state;
    }

    public Task<FormRecord?> GetBySourceKeyAsync(string sourceKey, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        var tenantId = RequireTenant();
        var trimmed = sourceKey.Trim();
        return context.Set<FormRecord>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.SourceKey == trimmed, ct);
    }

    public async Task<IReadOnlyList<FormRecordValue>> ListValuesByRecordIdAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormRecordValue>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.RecordId == recordId)
            .OrderBy(row => row.FieldId)
            .ThenBy(row => row.Position)
            .ToListAsync(ct);
    }

    public Task<FormVersion?> GetVersionAsync(Guid versionId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormVersion>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == versionId, ct);
    }

    public Task<FormDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormDefinition>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == definitionId, ct);
    }

    public void Add(FormRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        _ = RequireTenant();
        context.Set<FormRecord>().Add(record);
    }

    public void AddValues(IReadOnlyCollection<FormRecordValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _ = RequireTenant();
        if (values.Count == 0) return;
        context.Set<FormRecordValue>().AddRange(values);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
