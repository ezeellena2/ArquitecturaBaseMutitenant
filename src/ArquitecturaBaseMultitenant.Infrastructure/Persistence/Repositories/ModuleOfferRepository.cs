using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La misma clave global ordena el primer guardado y los cambios posteriores de la oferta.</summary>
internal sealed class ModuleOfferRepository(ApplicationDbContext context) : IModuleOfferRepository
{
    public async Task<ModuleOffer?> FindForUpdateAsync(string key, CancellationToken ct)
    {
        context.RequireTransaction();
        await context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.ModuleOffer(key)], ct);
        return await context.ModuleOffers.SingleOrDefaultAsync(row => row.FeatureKey == key, ct);
    }

    public void Add(ModuleOffer offer)
    {
        context.RequireTransaction();
        context.ModuleOffers.Add(offer);
    }

    public void MarkUpdated(ModuleOffer offer, uint expectedVersion)
    {
        context.RequireTransaction();
        var entry = context.Entry(offer);
        entry.Property(row => row.Version).OriginalValue = expectedVersion;
        entry.Property(row => row.IsOffered).IsModified = true;
        entry.Property(row => row.Reason).IsModified = true;
    }
}
