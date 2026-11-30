using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp.Persistence;

internal sealed class WhatsAppCustomerRepository(ApplicationDbContext context, ITenantContext tenant) : IWhatsAppCustomerRepository
{
    public Task LockAsync(CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "whatsapp-customers", "all")], ct);

    public async Task<WhatsAppCustomer?> GetByWaIdForUpdateAsync(string waId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        // Una importación puede agregar el mismo número dos veces antes de guardar: el agregado todavía no tiene fila que bloquear.
        if (context.Set<WhatsAppCustomer>().Local.SingleOrDefault(value => value.WaId == waId) is { } local
            && context.Entry(local).State == EntityState.Added) return local;
        return (await LockedAsync(context.Set<WhatsAppCustomer>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."WhatsAppCustomers" WHERE "TenantId" = {tenantId} AND "WaId" = {waId} FOR UPDATE
            """), ct)).SingleOrDefault();
    }

    public async Task<IReadOnlyList<WhatsAppCustomer>> ListByWaIdsForUpdateAsync(IReadOnlyCollection<string> waIds, CancellationToken ct)
    {
        context.RequireTransaction();
        if (waIds.Count == 0) return [];
        var tenantId = tenant.RequiredTenantId;
        string[] numbers = [.. waIds.Distinct(StringComparer.Ordinal)];
        // En orden de Id, como cualquier otro que tome varias: dos que bloquean las mismas filas no se cruzan.
        return await LockedAsync(context.Set<WhatsAppCustomer>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."WhatsAppCustomers" WHERE "TenantId" = {tenantId} AND "WaId" = ANY({numbers})
            ORDER BY "Id" FOR UPDATE
            """), ct);
    }

    public async Task<WhatsAppCustomer?> GetAsync(Guid id, uint? expectedVersion, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        var row = await context.Set<WhatsAppCustomer>().SingleOrDefaultAsync(value => value.TenantId == tenantId && value.Id == id, ct);
        if (row is null || expectedVersion is not { } version) return row;
        if (row.Version != version) throw new ConcurrencyConflictException();
        context.Entry(row).Property(value => value.Version).OriginalValue = version;
        return row;
    }

    public void Add(WhatsAppCustomer customer) { context.RequireTransaction(); _ = tenant.RequiredTenantId; context.Set<WhatsAppCustomer>().Add(customer); }

    /// <summary>
    /// Las filas ya bloqueadas. Las que EF seguía de antes del lock se releen, porque repetir la consulta no refresca esa
    /// instancia (guardado.md); las que llegan nuevas ya traen lo último confirmado.
    /// </summary>
    private async Task<IReadOnlyList<WhatsAppCustomer>> LockedAsync(IQueryable<WhatsAppCustomer> lockedRows, CancellationToken ct)
    {
        var tracked = context.Set<WhatsAppCustomer>().Local.Select(value => value.Id).ToHashSet();
        var rows = await lockedRows.ToArrayAsync(ct);
        foreach (var row in rows.Where(row => tracked.Contains(row.Id) && context.Entry(row).State == EntityState.Unchanged))
            await context.Entry(row).ReloadAsync(ct);
        return rows;
    }
}
