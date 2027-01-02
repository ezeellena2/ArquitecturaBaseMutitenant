using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee por identidad de precio aceptado y por el par organización y clave. Los motivos salen solo para Plataforma.</summary>
internal sealed class ModuleLimitDataReader(ApplicationDbContext context) : IModuleLimitDataReader
{
    public async Task<IReadOnlyList<ModulePriceRow>> ListPricesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        var prices = context.Set<ModulePrice>().AsNoTracking().Where(row => ids.Contains(row.Id));
        var rows = await ModulePriceMapping.Project(prices).ToArrayAsync(ct);
        return rows.Select(row => ModulePriceMapping.ToRow(row).Price).ToArray();
    }

    public async Task<IReadOnlyList<ModuleOverrideRow>> ListOverridesAsync(Guid organizationId,
        IReadOnlyCollection<string> keys, CancellationToken ct)
    {
        var rows = await context.Set<TenantLimitOverride>().AsNoTracking()
            .Where(row => row.TenantId == organizationId && keys.Contains(row.LimitKey))
            .Select(row => new { row.TenantId, row.LimitKey, row.Value, row.Currency, row.ExpiresAtUtc }).ToArrayAsync(ct);
        return rows.Select(row => new ModuleOverrideRow(row.TenantId,
            ToLimit(row.LimitKey, row.Value, row.Currency), row.ExpiresAtUtc)).ToArray();
    }

    public async Task<IReadOnlyList<ModuleOverrideDetailRow>> ListOverrideDetailsAsync(Guid organizationId, CancellationToken ct) =>
        await context.Set<TenantLimitOverride>().AsNoTracking().Where(row => row.TenantId == organizationId)
            .Select(row => new ModuleOverrideDetailRow(row.LimitKey, row.ExpiresOn, row.Reason, row.Version)).ToArrayAsync(ct);

    internal static ModuleLimitCeiling ToLimit(string key, decimal value, string? currency)
    {
        if (currency is not null)
            return new(key, null, new Money(value, CurrencyCode.Create(currency).Value));
        if (value != decimal.Truncate(value)) throw new InvalidOperationException("Non-integral module count.");
        return new(key, checked((int)value), null);
    }
}
