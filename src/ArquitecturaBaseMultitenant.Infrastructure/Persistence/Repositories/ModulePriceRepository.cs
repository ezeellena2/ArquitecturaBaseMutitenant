using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Features;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Readers;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>Bloquea la fila única hasta el commit, también frente a una edición de plazos desde Configuración.</summary>
internal sealed class ModulePriceRepository(ApplicationDbContext context) : IModulePriceRepository
{
    public Task<ModuleTermsRow> LockTermsAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        return context.PlatformSettings.FromSqlInterpolated($"""
            SELECT *, xmin FROM platform."PlatformSettings" WHERE "Id" = {PlatformSettings.SingletonId} ORDER BY "Id" FOR NO KEY UPDATE
            """).AsNoTracking().Select(row => new ModuleTermsRow(row.ModuleTrialDays, row.ModulePriceNoticeDays, row.Version))
            .SingleAsync(ct);
    }

    public Task<bool> ExistsAsync(string key, DateOnly startsOn, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.Set<ModulePrice>().AnyAsync(row => row.FeatureKey == key && row.StartsOn == startsOn, ct);
    }

    public void Add(ModulePublishedPriceRow publication, string reason)
    {
        context.RequireTransaction();
        context.Set<ModulePrice>().Add(ModulePriceMapping.ToEntity(publication, reason));
    }
}
