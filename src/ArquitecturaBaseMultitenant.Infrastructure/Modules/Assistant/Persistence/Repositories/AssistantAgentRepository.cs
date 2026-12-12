using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantAgentRepository(ApplicationDbContext context, ITenantContext tenant) : IAssistantAgentRepository, IAssistantAgentSnapshotReader
{
    public async Task<AssistantAgentSnapshotRow> ReadAsync(CancellationToken ct) =>
        new(await FindPrimaryAsync(false, ct), await FindKnowledgeAsync(false, ct));

    public Task LockAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        return context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "assistant", "agents")], ct);
    }

    public Task<AssistantAgent?> FindPrimaryAsync(bool track, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var query = context.Set<AssistantAgent>().Where(agent => agent.TenantId == tenantId && agent.IsPrimary);
        return (track ? query : query.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public Task<AssistantKnowledge?> FindKnowledgeAsync(bool track, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var query = context.Set<AssistantKnowledge>().Where(knowledge => knowledge.TenantId == tenantId);
        return (track ? query : query.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public void Add(AssistantAgent agent)
    {
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.Add(agent);
    }

    public void Add(AssistantKnowledge knowledge)
    {
        context.RequireTransaction();
        _ = tenant.RequiredTenantId;
        context.Add(knowledge);
    }
}
