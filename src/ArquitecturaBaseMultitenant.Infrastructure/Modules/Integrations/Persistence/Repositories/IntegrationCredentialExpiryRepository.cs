using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Models;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;

/// <summary>Busca las credenciales vigentes por su vencimiento y bloquea las que se van a avisar: dos copias no avisan lo mismo.</summary>
internal sealed class IntegrationCredentialExpiryRepository(ApplicationDbContext context, ITenantContext tenantContext,
    IFeatureCatalog catalog) : IIntegrationCredentialExpiryRepository
{
    public async Task<IReadOnlyList<Guid>> ListOrganizationsAsync(DateTime nowUtc, DateTime cutoffUtc,
        CancellationToken cancellationToken)
    {
        // Con el módulo apagado no se avisa ni se marca nada: entrar la volvería a traer en cada vuelta. Una suspendida entra: reactivarla no
        // deja otro aviso.
        var organizations = context.Tenants.AsNoTracking()
            .Where(tenant => tenant.Kind == TenantKind.Business)
            .WithModule(context, catalog.All.Single(module => module.Key == IntegrationsFeature.Key), nowUtc);
        return await (from secret in context.Set<IntegrationCredentialSecret>().AsNoTracking()
                      where secret.RevokedAtUtc == null && secret.ExpiresAtUtc > nowUtc && secret.ExpiresAtUtc <= cutoffUtc
                          && secret.ExpiryNoticeForUtc != secret.ExpiresAtUtc
                      join tenant in organizations on secret.TenantId equals tenant.Id
                      select secret.TenantId)
            .Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DateTime>> ListUnreportedDatesAsync(DateTime nowUtc, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        return await context.Set<IntegrationCredentialSecret>().AsNoTracking()
            .Where(secret => secret.TenantId == tenantId && secret.RevokedAtUtc == null && secret.ExpiresAtUtc > nowUtc
                && secret.ExpiryNoticeForUtc != secret.ExpiresAtUtc)
            .Select(secret => secret.ExpiresAtUtc).Distinct().ToArrayAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<IntegrationCredentialExpiryRow>> ListWindowAsync(DateTime nowUtc, DateTime cutoffUtc,
        int limit, CancellationToken cancellationToken)
    {
        _ = tenantContext.RequiredTenantId;
        return await context.Set<IntegrationCredential>().AsNoTracking()
            .Where(row => row.RevokedAtUtc == null && row.ExpiresAtUtc > nowUtc && row.ExpiresAtUtc <= cutoffUtc)
            .OrderByDescending(row => row.ExpiresAtUtc).ThenBy(row => row.Id).Take(limit)
            .Select(row => new IntegrationCredentialExpiryRow(row.Id, row.Name, row.ExpiresAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<IntegrationCredentialSecret>> LockUnreportedAsync(DateTime nowUtc, DateTime cutoffUtc,
        int limit, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        // Espera a quien la está rotando o revocando: salteada, nadie más volvería a mirarla. Al soltarla se relee, y si cambió queda afuera.
        return await context.Set<IntegrationCredentialSecret>().FromSql($"""
            SELECT * FROM identity."IntegrationCredentialSecrets"
            WHERE "TenantId" = {tenantId} AND "RevokedAtUtc" IS NULL AND "ExpiresAtUtc" > {nowUtc}
                AND "ExpiresAtUtc" <= {cutoffUtc} AND "ExpiryNoticeForUtc" IS DISTINCT FROM "ExpiresAtUtc"
            ORDER BY "ExpiresAtUtc", "CredentialId" LIMIT {limit} FOR UPDATE
            """).ToListAsync(cancellationToken);
    }
}
