using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;

internal sealed class IntegrationCredentialSecretRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IIntegrationCredentialSecretRepository
{
    public void Add(IntegrationCredentialSecret secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        context.RequireTransaction();
        if (secret.TenantId != tenantContext.RequiredTenantId)
            throw new InvalidOperationException("The secret belongs to a different organization.");
        context.Set<IntegrationCredentialSecret>().Add(secret);
    }

    public Task<IntegrationCredentialSecret> GetForCredentialAsync(Guid credentialId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<IntegrationCredentialSecret>().SingleAsync(
            row => row.TenantId == tenantId && row.CredentialId == credentialId, cancellationToken);
    }

    public Task RecordUseAsync(Guid credentialId, string prefix, DateTime utcNow, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var beforeUtc = utcNow - IntegrationCredentialSecret.UsageWriteInterval;
        return context.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE identity."IntegrationCredentialSecrets"
            SET "LastUsedAtUtc" = {utcNow}
            WHERE "TenantId" = {tenantId} AND "CredentialId" = {credentialId} AND "Prefix" = {prefix}
              AND "RevokedAtUtc" IS NULL AND "ExpiresAtUtc" > {utcNow}
              AND ("LastUsedAtUtc" IS NULL OR "LastUsedAtUtc" <= {beforeUtc})
            """, cancellationToken);
    }
}
