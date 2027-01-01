using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Settings;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Dos búsquedas por índice en la misma consulta y sobre el mismo instante, sin recorrer la serie.</summary>
internal sealed class ModulePriceReader(ApplicationDbContext context) : IModulePriceReader
{
    internal sealed record Snapshot(ModuleTermsRow Terms, ModulePriceMapping.StoredPrice? Current, ModulePriceMapping.StoredPrice? Next);

    internal IQueryable<Snapshot> Query(string key, DateTime nowUtc)
    {
        var prices = context.Set<ModulePrice>().AsNoTracking().Where(row => row.FeatureKey == key);
        var current = prices.Where(p => p.StartsAtUtc <= nowUtc).OrderByDescending(p => p.StartsAtUtc);
        var next = prices.Where(p => p.StartsAtUtc > nowUtc).OrderBy(p => p.StartsAtUtc);
        var before = ModulePriceMapping.Project(current);
        var after = ModulePriceMapping.Project(next);
        return context.PlatformSettings.AsNoTracking().Where(row => row.Id == PlatformSettings.SingletonId)
            .Select(row => new Snapshot(new ModuleTermsRow(row.ModuleTrialDays, row.ModulePriceNoticeDays, row.Version),
                before.FirstOrDefault(), after.FirstOrDefault()));
    }

    public async Task<ModulePriceSnapshotRow> ReadAsync(string key, DateTime nowUtc, CancellationToken ct)
    {
        var result = await Query(key, nowUtc).SingleAsync(ct);
        return new(result.Terms, result.Current is null ? null : ModulePriceMapping.ToRow(result.Current),
            result.Next is null ? null : ModulePriceMapping.ToRow(result.Next));
    }
}
