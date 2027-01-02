using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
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

    /// <summary>
    /// Parte de la oferta de cada módulo y busca por índice su precio vigente y el próximo, sin recorrer la serie. Un módulo que nunca se
    /// ofreció no tiene oferta ni precio que mostrar.
    /// </summary>
    public async Task<(ModuleTermsRow Terms, IReadOnlyDictionary<string, (ModulePublishedPriceRow? Current, ModulePublishedPriceRow? Next)> Prices)>
        ListAsync(IReadOnlyCollection<string> keys, DateTime nowUtc, CancellationToken ct)
    {
        var terms = await context.PlatformSettings.AsNoTracking().Where(row => row.Id == PlatformSettings.SingletonId)
            .Select(row => new ModuleTermsRow(row.ModuleTrialDays, row.ModulePriceNoticeDays, row.Version)).SingleAsync(ct);
        var prices = context.Set<ModulePrice>().AsNoTracking();
        var rows = await context.ModuleOffers.AsNoTracking().Where(offer => offer.IsOffered && keys.Contains(offer.FeatureKey))
            .Select(offer => new
            {
                offer.FeatureKey,
                Current = ModulePriceMapping.Project(prices.Where(row => row.FeatureKey == offer.FeatureKey && row.StartsAtUtc <= nowUtc)
                    .OrderByDescending(row => row.StartsAtUtc)).FirstOrDefault(),
                Next = ModulePriceMapping.Project(prices.Where(row => row.FeatureKey == offer.FeatureKey && row.StartsAtUtc > nowUtc)
                    .OrderBy(row => row.StartsAtUtc)).FirstOrDefault(),
            }).ToArrayAsync(ct);
        return (terms, rows.ToDictionary(row => row.FeatureKey, row =>
            (row.Current is null ? null : ModulePriceMapping.ToRow(row.Current), row.Next is null ? null : ModulePriceMapping.ToRow(row.Next)),
            StringComparer.Ordinal));
    }

    public async Task<PagedResult<ModulePriceHistoryRow>> ListHistoryAsync(string key, PagedRequest page, CancellationToken ct)
    {
        var rows = await context.Set<ModulePrice>().AsNoTracking().Where(row => row.FeatureKey == key)
            .OrderByDescending(row => row.StartsAtUtc).ThenByDescending(row => row.Id)
            .Select(row => new
            {
                Price = new ModulePriceMapping.StoredPrice(row.Id, row.FeatureKey, row.Amount, row.Currency, row.StartsOn, row.StartsAtUtc,
                    row.Limits, row.TimeZoneId, row.NoticeDays, row.NoticeDueAtUtc, row.TermsRevision),
                row.Reason,
                row.CreatedAtUtc,
                row.CreatedBy,
                Name = context.Users.Where(user => user.Id == row.CreatedBy && user.DeletedAtUtc == null)
                    .Select(user => user.DisplayName).FirstOrDefault(),
            }).ToPagedResultAsync(page, ct);
        return rows.Map(row => new ModulePriceHistoryRow(ModulePriceMapping.ToRow(row.Price), row.Reason, row.CreatedAtUtc, row.CreatedBy, row.Name));
    }
}
