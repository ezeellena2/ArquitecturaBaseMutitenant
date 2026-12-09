using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Integrations.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Common.Exceptions;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Domain.Integrations;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Integrations.Persistence.Repositories;

internal sealed class IntegrationCredentialRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IIntegrationCredentialRepository
{
    // Los nombres pueden reutilizarse apenas vence la credencial anterior: un índice parcial no puede comparar now().
    // Serializa el alta y los cambios que compiten por el nombre, además de rotar contra dar de baja.
    public Task LockAsync(CancellationToken cancellationToken) => context.AcquireAdvisoryLocksAsync(
        [AdvisoryLockKeys.For(tenantContext.RequiredTenantId, "integrations", "management")], cancellationToken);

    public async Task<IntegrationCredential?> GetByIdAsync(Guid id, uint expectedVersion, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        var credential = await context.Set<IntegrationCredential>().SingleOrDefaultAsync(row => row.Id == id, cancellationToken);
        if (credential is not null && credential.Version != expectedVersion)
            throw new ConcurrencyConflictException("The integration was changed concurrently.");
        return credential;
    }

    public async Task<IReadOnlyList<IntegrationCredentialRole>> ListAssignmentsAsync(Guid credentialId, CancellationToken cancellationToken)
    {
        context.RequireTransaction();
        return await context.Set<IntegrationCredentialRole>().Where(row => row.CredentialId == credentialId)
            .ToArrayAsync(cancellationToken);
    }

    public void Add(IntegrationCredential credential)
    {
        context.RequireTransaction();
        context.Set<IntegrationCredential>().Add(credential);
    }

    public void MarkUpdated(IntegrationCredential credential)
    {
        context.RequireTransaction();
        context.Entry(credential).State = EntityState.Modified;
    }

    public void AddAssignments(IEnumerable<IntegrationCredentialRole> roles)
    {
        context.RequireTransaction();
        context.Set<IntegrationCredentialRole>().AddRange(roles);
    }

    public void RemoveAssignments(IEnumerable<IntegrationCredentialRole> roles)
    {
        context.RequireTransaction();
        context.Set<IntegrationCredentialRole>().RemoveRange(roles);
    }
}
