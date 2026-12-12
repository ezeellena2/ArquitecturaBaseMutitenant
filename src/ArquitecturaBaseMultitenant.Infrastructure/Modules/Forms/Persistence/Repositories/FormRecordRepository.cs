using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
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

    public Task<FormRecord?> FindAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormRecord>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == recordId, ct);
    }

    public Task<FormRecord?> LockAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormRecord>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."FormRecords"
            WHERE "TenantId" = {tenantId} AND "Id" = {recordId}
            FOR NO KEY UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public async Task SupersedeAsync(FormRecord original, DateTime atUtc, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        original.Supersede(atUtc);
        // PostgreSQL necesita ver libre el número antes del INSERT en el índice parcial. La UoW sigue siendo única.
        var updated = await context.Set<FormRecord>().Where(row => row.TenantId == tenantId && row.Id == original.Id
                && row.Version == original.Version && row.SupersededAtUtc == null)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.State, original.State)
                .SetProperty(row => row.SupersededAtUtc, original.SupersededAtUtc), ct);
        if (updated != 1) throw new ConcurrencyConflictException("The record changed since it was read.");
        context.Entry(original).State = EntityState.Detached;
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

    public async Task<IReadOnlyList<FormRecordRowValue>> ListRowValuesByRecordIdAsync(Guid recordId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormRecordRowValue>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.RecordId == recordId)
            .OrderBy(row => row.RowPosition).ThenBy(row => row.FieldId)
            .ToListAsync(ct);
    }

    public Task<FormVersion?> GetVersionAsync(Guid versionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<FormVersion>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == versionId, ct);
    }

    public Task<FormDefinition?> GetDefinitionAsync(Guid definitionId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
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

    public void AddRowValues(IReadOnlyCollection<FormRecordRowValue> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _ = RequireTenant();
        if (values.Count > 0) context.Set<FormRecordRowValue>().AddRange(values);
    }

    public async Task AddCatalogFieldsAsync(IReadOnlyCollection<FormRecordCatalogField> fields, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var tenantId = RequireTenant();
        if (fields.Count == 0) return;

        var ordered = fields
            .OrderBy(f => f.DefinitionId)
            .ThenBy(f => f.FieldId)
            .ThenBy(f => f.CatalogFieldId)
            .ToArray();

        var definitionIds = ordered.Select(f => f.DefinitionId).ToArray();
        var fieldIds = ordered.Select(f => f.FieldId).ToArray();
        var catalogFieldIds = ordered.Select(f => f.CatalogFieldId).ToArray();
        var keys = ordered.Select(f => f.Key).ToArray();
        var names = ordered.Select(f => f.Name).ToArray();
        var types = ordered.Select(f => f.Type.ToString()).ToArray();
        var positions = ordered.Select(f => f.Position).ToArray();

        await context.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO tenant."FormRecordCatalogFields" ("TenantId", "DefinitionId", "FieldId", "CatalogFieldId", "Key", "Name", "Type", "Position")
            SELECT {tenantId}, u."DefinitionId", u."FieldId", u."CatalogFieldId", u."Key", u."Name", u."Type", u."Position"
            FROM unnest({definitionIds}::uuid[], {fieldIds}::uuid[], {catalogFieldIds}::uuid[], {keys}::text[], {names}::text[], {types}::text[], {positions}::integer[])
              AS u("DefinitionId", "FieldId", "CatalogFieldId", "Key", "Name", "Type", "Position")
            ON CONFLICT ("TenantId", "DefinitionId", "FieldId", "CatalogFieldId")
            DO UPDATE SET "Name" = EXCLUDED."Name", "Position" = EXCLUDED."Position"
            WHERE tenant."FormRecordCatalogFields"."Name" IS DISTINCT FROM EXCLUDED."Name"
               OR tenant."FormRecordCatalogFields"."Position" IS DISTINCT FROM EXCLUDED."Position"
            """, ct);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
