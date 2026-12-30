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

    /// <summary>
    /// El bloqueo de la fila de valores de una persona, que puede no existir todavía: lo toman quien guarda sus valores y quien la
    /// borra al terminar su membresía (precisión 6).
    /// </summary>
    internal static string MemberLockKey(Guid tenantId, Guid memberId) => AdvisoryLockKeys.For(tenantId, "forms-person-data-member", memberId);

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
    // acotado a las filas de la organización, una por persona. FOR UPDATE toma el bloqueo de cada fila (en la fila, no en la tabla
    // de bloqueos): quien la guarda o la borra en paralelo espera, y la que cambió antes se lee con su versión nueva.
    public async Task<IReadOnlyList<FormPersonDataValues>> ListValuesWithAsync(Guid personDataId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var key = personDataId.ToString("D");
        return await context.Set<FormPersonDataValues>().FromSql($"""
                SELECT *, xmin FROM tenant."FormPersonDataValues"
                WHERE "TenantId" = {tenantId} AND ("Values" -> {key}) IS NOT NULL
                ORDER BY "Id"
                FOR UPDATE
                """)
            .ToListAsync(ct);
    }

    public void Add(FormPersonDataDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _ = RequireTenant();
        context.Set<FormPersonDataDefinition>().Add(definition);
    }

    // Los datos, en una llamada: AcquireAdvisoryLocksAsync los ordena por su texto, así dos guardados los toman en el mismo orden;
    // la persona, en la suya, después (precisión 6).
    public async Task LockForValuesAsync(IReadOnlyCollection<Guid> personDataIds, Guid memberId, CancellationToken ct)
    {
        await LockDataAsync(personDataIds, ct);
        await context.AcquireAdvisoryLocksAsync([MemberLockKey(RequireTenant(), memberId)], ct);
    }

    public Task LockDataAsync(IReadOnlyCollection<Guid> personDataIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(personDataIds);
        var tenantId = RequireTenant();
        return context.AcquireAdvisoryLocksAsync(personDataIds.Select(dataId => DataLockKey(tenantId, dataId)), ct);
    }

    public Task LockSourcesAsync(IReadOnlyCollection<Guid> catalogIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(catalogIds);
        var tenantId = RequireTenant();
        return context.AcquireAdvisoryLocksAsync(catalogIds.Select(catalogId => FormCatalogRepository.LockKey(tenantId, catalogId)), ct);
    }

    public async Task<FormPersonDataValues?> GetValuesAsync(Guid memberId, uint? expectedVersion, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        var values = await context.Set<FormPersonDataValues>()
            .SingleOrDefaultAsync(row => row.TenantId == tenantId && row.MemberId == memberId, ct);
        if (values is not null && expectedVersion is { } version)
            context.Entry(values).Property(row => row.Version).OriginalValue = version;
        return values;
    }

    // Un cambio de tipo o fuente de otro dato también puede modificar esta fila mediante ListValuesWithAsync.
    public Task<FormPersonDataValues?> LockValuesAsync(Guid memberId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        return context.Set<FormPersonDataValues>().FromSql($"""
                SELECT *, xmin FROM tenant."FormPersonDataValues"
                WHERE "TenantId" = {tenantId} AND "MemberId" = {memberId}
                ORDER BY "Id"
                FOR UPDATE
                """)
            .AsNoTracking().SingleOrDefaultAsync(ct);
    }

    public void AddValues(FormPersonDataValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _ = RequireTenant();
        context.Set<FormPersonDataValues>().Add(values);
    }

    public async Task LockMemberAsync(Guid memberId, CancellationToken ct)
    {
        var tenantId = RequireTenant();
        await context.AcquireAdvisoryLocksAsync([MemberLockKey(tenantId, memberId)], ct);
    }

    public void RemoveValues(FormPersonDataValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        _ = RequireTenant();
        context.Set<FormPersonDataValues>().Remove(values);
    }

    private Guid RequireTenant()
    {
        context.RequireTransaction();
        return tenantContext.RequiredTenantId;
    }
}
