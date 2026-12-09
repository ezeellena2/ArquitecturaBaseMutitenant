using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;

internal sealed class IntegrationFeedbackRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IIntegrationFeedbackRepository
{
    public async Task<bool> LockActiveCredentialAsync(Guid credentialId, DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        var locked = await context.Database.SqlQuery<Guid>($"""
            SELECT "Id" AS "Value" FROM tenant."IntegrationCredentials"
            WHERE "TenantId" = {tenantId} AND "Id" = {credentialId}
              AND "RevokedAtUtc" IS NULL AND "ExpiresAtUtc" > {nowUtc}
            FOR SHARE
            """).ToArrayAsync(cancellationToken);
        return locked.Length == 1;
    }

    public void Add(IntegrationFeedback feedback)
    {
        context.RequireTransaction();
        context.Set<IntegrationFeedback>().Add(feedback);
    }

    public Task<int> RemoveExpiredBatchAsync(DateTime beforeUtc, int count, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var tenantId = tenantContext.RequiredTenantId;
        return context.Database.ExecuteSqlInterpolatedAsync($"""
            WITH expired AS (
                SELECT "TenantId", "Id"
                FROM tenant."IntegrationFeedback"
                WHERE "TenantId" = {tenantId} AND "CreatedAtUtc" <= {beforeUtc}
                ORDER BY "CreatedAtUtc", "Id" LIMIT {count} FOR UPDATE SKIP LOCKED
            )
            DELETE FROM tenant."IntegrationFeedback" AS feedback
            USING expired
            WHERE feedback."TenantId" = expired."TenantId" AND feedback."Id" = expired."Id"
            """, cancellationToken);
    }
}
