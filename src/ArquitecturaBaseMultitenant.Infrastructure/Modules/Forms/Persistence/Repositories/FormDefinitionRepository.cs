using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>Prepara la escritura de definiciones de formularios dentro de la UoW del servicio (E14, B3).</summary>
internal sealed class FormDefinitionRepository(ApplicationDbContext context, ITenantContext tenantContext) : IFormDefinitionRepository
{
    public Task LockPrefixAsync(CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantId, "forms-prefix", "all")], ct);
    }

    public async Task<FormDefinition?> GetByIdAsync(Guid formId, uint expectedVersion, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var definition = await context.Set<FormDefinition>()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == formId, ct);
        if (definition is not null)
        {
            context.Entry(definition).Property(row => row.Version).OriginalValue = expectedVersion;
        }

        return definition;
    }

    public Task<FormDefinitionState?> LockStateAsync(Guid formId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormDefinitionState>().FromSqlInterpolated($"""
            SELECT * FROM tenant."FormDefinitionStates"
            WHERE "TenantId" = {tenantId} AND "DefinitionId" = {formId}
            FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);
    }

    public void Add(FormDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Set<FormDefinition>().Add(definition);
    }

    public void AddState(FormDefinitionState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _ = RequireTenant();
        context.Set<FormDefinitionState>().Add(state);
    }

    public void MarkUpdated(FormDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Entry(definition).State = EntityState.Modified;
    }

    public void Remove(FormDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Set<FormDefinition>().Remove(definition);
    }

    public void Touch(FormDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Entry(definition).Property(row => row.ModifiedAtUtc).IsModified = true;
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
