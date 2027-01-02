using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Features;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence.Repositories;

/// <summary>La organización sale del alcance activo: ninguna clave del pedido llega a la prueba de otra.</summary>
internal sealed class ModuleTrialRepository(ApplicationDbContext context, ITenantContext tenant) : IModuleTrialRepository
{
    public Task<bool> ExistsAsync(string key, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.ModuleTrials.AnyAsync(row => row.TenantId == tenant.RequiredTenantId && row.FeatureKey == key, ct);
    }

    public void Add(ModuleTrial trial)
    {
        context.RequireTransaction();
        if (trial.TenantId != tenant.RequiredTenantId) throw new InvalidOperationException("A trial must match the active organization.");
        context.ModuleTrials.Add(trial);
    }
}
