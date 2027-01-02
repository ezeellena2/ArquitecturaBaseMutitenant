using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;

/// <summary>Lee la oferta y su autor actual. Agrupa las organizaciones en PostgreSQL sin traer sus identificadores.</summary>
internal sealed class ModuleOfferReader(ApplicationDbContext context) : IModuleOfferReader
{
    public async Task<IReadOnlyDictionary<string, ModuleOfferRow>> ListAsync(IReadOnlyList<FeatureDefinition> modules,
        DateTime nowUtc, CancellationToken ct)
    {
        if (modules.Count == 0) return new Dictionary<string, ModuleOfferRow>();
        var keys = modules.Select(module => module.Key).ToArray();
        var offers = await context.ModuleOffers.AsNoTracking().Where(row => keys.Contains(row.FeatureKey))
            .Select(row => new
            {
                row.FeatureKey,
                row.IsOffered,
                row.AllowsRequest,
                row.AllowsTrial,
                row.Version,
                row.Reason,
                AtUtc = row.ModifiedAtUtc ?? row.CreatedAtUtc,
                By = row.ModifiedBy ?? row.CreatedBy,
                Name = context.Users.Where(user => user.Id == (row.ModifiedBy ?? row.CreatedBy) && user.DeletedAtUtc == null)
                    .Select(user => user.DisplayName).FirstOrDefault(),
            }).ToDictionaryAsync(row => row.FeatureKey, ct);

        // Una consulta para todas las claves. WithModule cuenta una sola vez aunque haya varias vías vigentes.
        var tenants = context.Tenants.AsNoTracking().Where(row => row.Kind == TenantKind.Business);
        var active = modules.Select(module => tenants.WithModule(context, module, nowUtc).Select(_ => module.Key))
            .Aggregate((left, right) => left.Concat(right));
        var counts = await active.GroupBy(key => key).Select(group => new { Key = group.Key, Total = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Total, ct);
        var pending = await context.ModuleRequests.AsNoTracking()
            .Where(row => keys.Contains(row.FeatureKey) && row.State == ModuleRequestState.Pending)
            .GroupBy(row => row.FeatureKey).Select(group => new { Key = group.Key, Total = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Total, ct);
        return keys.ToDictionary(key => key, key =>
        {
            var offer = offers.GetValueOrDefault(key);
            var change = offer?.By is { } id
                ? new ModuleOfferChange(offer.AtUtc, new ModuleRequestActor(id, offer.Name), offer.Reason)
                : null;
            return new ModuleOfferRow(offer?.IsOffered ?? false, offer?.Version ?? 0, change, counts.GetValueOrDefault(key),
                pending.GetValueOrDefault(key), offer?.AllowsRequest ?? true, offer?.AllowsTrial ?? false);
        }, StringComparer.Ordinal);
    }
}
