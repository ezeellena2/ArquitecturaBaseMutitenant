using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Helpdesk.Persistence.Repositories;

/// <summary>Consulta el índice del actor y prepara el alta bajo el bloqueo de la persona o de la credencial.</summary>
internal sealed class HelpdeskRequestRepository(ApplicationDbContext context, ITenantContext tenantContext)
    : IHelpdeskRequestRepository
{
    public Task LockCredentialAsync(Guid credentialId, CancellationToken ct) =>
        context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenantContext.RequiredTenantId, "helpdesk", credentialId)], ct);

    public Task<bool> HasReceiptAsync(Guid id, Guid credentialId, CancellationToken ct)
    {
        var tenantId = tenantContext.RequiredTenantId;
        return context.Set<HelpdeskRequest>().AsNoTracking().AnyAsync(row =>
            row.TenantId == tenantId && row.Id == id && row.CredentialId == credentialId, ct);
    }

    public Task<DateTime?> FindLimitingRequestAsync(Guid authorId, DateTime afterUtc, int limit, CancellationToken ct) =>
        LimitAsync(context.Set<HelpdeskRequest>().Where(row => row.AuthorId == authorId), afterUtc, limit, ct);

    public Task<DateTime?> FindCredentialLimitAsync(Guid credentialId, DateTime afterUtc, int limit, CancellationToken ct) =>
        LimitAsync(context.Set<HelpdeskRequest>().Where(row => row.CredentialId == credentialId), afterUtc, limit, ct);

    private Task<DateTime?> LimitAsync(IQueryable<HelpdeskRequest> rows, DateTime afterUtc, int limit, CancellationToken ct)
    {
        // La primera consulta evita abrir capturas sin cupo. El alta vuelve a consultar bajo el bloqueo del actor.
        var tenantId = tenantContext.RequiredTenantId;
        // Si Plataforma bajó el cupo, esperar solo al pedido más antiguo podría dejar a la persona aún sin lugar.
        return rows.AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.CreatedAtUtc > afterUtc)
            .OrderByDescending(row => row.CreatedAtUtc).ThenByDescending(row => row.Id)
            .Skip(limit - 1)
            .Select(row => (DateTime?)row.CreatedAtUtc)
            .FirstOrDefaultAsync(ct);
    }

    public void Add(HelpdeskRequest request, HelpdeskParticipant? author)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        context.Set<HelpdeskRequest>().Add(request);
        if (author is not null) context.Set<HelpdeskParticipant>().Add(author);
    }

    public void AddCapture(HelpdeskRequestFile link)
    {
        context.RequireTransaction();
        _ = tenantContext.RequiredTenantId;
        context.Set<HelpdeskRequestFile>().Add(link);
    }
}
