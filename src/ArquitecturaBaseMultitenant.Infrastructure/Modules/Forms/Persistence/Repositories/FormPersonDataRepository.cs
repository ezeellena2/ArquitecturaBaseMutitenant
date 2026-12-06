using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Forms.Persistence.Repositories;

/// <summary>Prepara la escritura de los datos de las personas (E16); el guardado ocurre en la UoW del caso de uso.</summary>
internal sealed class FormPersonDataRepository(ApplicationDbContext context, ITenantContext tenantContext) : IFormPersonDataRepository
{
    /// <summary>El bloqueo de las definiciones de la organización: el tope de activos, el nombre y la clave se deciden bajo él.</summary>
    internal static string DefinitionsLockKey(Guid tenantId) => AdvisoryLockKeys.For(tenantId, "forms-person-data", "all");

    /// <summary>El bloqueo de un dato: lo toman quien lo cambia y quien carga valores de las personas (precisión 6).</summary>
    internal static string DataLockKey(Guid tenantId, Guid personDataId) => AdvisoryLockKeys.For(tenantId, "forms-person-data", personDataId);

    // Cada bloqueo en su llamada: AcquireAdvisoryLocksAsync ordena las claves de una misma llamada por su texto, y la precisión 6
    // pide este orden (definiciones, dato y fuente), el mismo que sigue quien carga valores (datos, persona y fuentes).
    public async Task LockForDefinitionAsync(Guid? personDataId, Guid? sourceCatalogId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        await context.AcquireAdvisoryLocksAsync([DefinitionsLockKey(tenantId)], ct);
        if (personDataId is { } dataId) await context.AcquireAdvisoryLocksAsync([DataLockKey(tenantId, dataId)], ct);
        if (sourceCatalogId is { } catalogId)
            await context.AcquireAdvisoryLocksAsync([FormCatalogRepository.LockKey(tenantId, catalogId)], ct);
    }

    public async Task<IReadOnlyList<FormPersonDataDefinition>> ListAllAsync(CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return await context.Set<FormPersonDataDefinition>().AsNoTracking()
            .Where(data => data.TenantId == tenantId)
            .ToListAsync(ct);
    }

    public async Task<FormPersonDataDefinition?> GetByIdAsync(Guid personDataId, uint expectedVersion, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var data = await context.Set<FormPersonDataDefinition>()
            .SingleOrDefaultAsync(value => value.TenantId == tenantId && value.Id == personDataId, ct);
        if (data is not null) context.Entry(data).Property(value => value.Version).OriginalValue = expectedVersion;
        return data;
    }

    // La clave del jsonb es la identidad del dato como la escribe FormPersonDataValues (Guid "D"); sin índice para "?", pero
    // acotado a las filas de la organización, una por persona.
    public async Task<IReadOnlyList<FormPersonDataValues>> ListValuesWithAsync(Guid personDataId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var key = personDataId.ToString("D");
        return await context.Set<FormPersonDataValues>().FromSql($"""
                SELECT *, xmin FROM tenant."FormPersonDataValues"
                WHERE "TenantId" = {tenantId} AND ("Values" -> {key}) IS NOT NULL
                """)
            .ToListAsync(ct);
    }

    public void Add(FormPersonDataDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Set<FormPersonDataDefinition>().Add(definition);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
