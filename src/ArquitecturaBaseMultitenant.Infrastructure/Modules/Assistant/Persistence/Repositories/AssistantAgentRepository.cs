using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantAgentRepository(ApplicationDbContext context, ITenantContext tenant) : IAssistantAgentRepository, IAssistantAgentSnapshotReader
{
    public async Task<AssistantAgentSnapshotRow> ReadAsync(Guid id, CancellationToken ct) =>
        new(await FindAsync(id, false, ct), await FindKnowledgeAsync(false, ct));

    public async Task<PagedResult<ConversationAgentActionTargetRow>> ListTargetsAsync(ConversationAgentListRequest request, CancellationToken ct) =>
        (await ListAsync(request, ct)).Map(identity => new ConversationAgentActionTargetRow(identity.Id, identity.Name, identity.IsPrimary, identity.IsActive));

    private static readonly SortMap<AgentListRow> Sort = new()
    {
        ["name"] = agent => agent.Name,
        ["isPrimary"] = agent => agent.IsPrimary,
        ["status"] = agent => agent.IsActive,
        ["default"] = agent => new { Secondary = !agent.IsPrimary, agent.Name },
    };

    private static readonly SortDescriptor DefaultSort = new("default", Descending: false);

    public async Task<AssistantAgentSnapshotRow> ReadAsync(CancellationToken ct) =>
        new(await FindAsync(agentId: null, track: false, ct), await FindKnowledgeAsync(false, ct));

    public Task LockAsync(CancellationToken ct)
    {
        context.RequireTransaction();
        return context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, "assistant", "agents")], ct);
    }

    public Task<bool> LockActiveAsync(Guid agentId, CancellationToken ct)
    {
        context.RequireTransaction();
        // Los efectos del canal pueden compartir la lectura. La baja toma el lock exclusivo de esta misma fila.
        return context.Database.SqlQuery<bool>($"""
            SELECT "IsActive" AS "Value" FROM tenant."AssistantAgents"
            WHERE "TenantId" = {tenant.RequiredTenantId} AND "Id" = {agentId}
            FOR SHARE
            """).SingleOrDefaultAsync(ct);
    }

    public Task<AssistantAgent?> FindAsync(Guid? agentId, bool track, CancellationToken ct)
    {
        if (track && agentId is { } selectedId)
        {
            context.RequireTransaction();
            return context.Set<AssistantAgent>().FromSql($"""
                SELECT *, xmin FROM tenant."AssistantAgents"
                WHERE "TenantId" = {tenant.RequiredTenantId} AND "Id" = {selectedId}
                FOR UPDATE
                """).SingleOrDefaultAsync(ct);
        }
        var agents = Agents();
        var query = agentId is { } id ? agents.Where(agent => agent.Id == id) : agents.Where(agent => agent.IsPrimary);
        return (track ? query : query.AsNoTracking()).SingleOrDefaultAsync(ct);
    }

    public Task<PagedResult<ConversationAgentIdentity>> ListAsync(ConversationAgentListRequest request, CancellationToken ct)
    {
        var agents = Agents().AsNoTracking().ApplySearch(request.Search, agent => agent.Name);
        if (request.Status != ConversationAgentStatus.All)
        {
            var active = request.Status == ConversationAgentStatus.Active;
            agents = agents.Where(agent => agent.IsActive == active);
        }
        return agents.Select(agent => new AgentListRow { Id = agent.Id, Name = agent.Name, IsPrimary = agent.IsPrimary, IsActive = agent.IsActive })
            .ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, agent => agent.Id)
            .Select(agent => new ConversationAgentIdentity(agent.Id, agent.Name, agent.IsPrimary, agent.IsActive))
            .ToPagedResultAsync(request, ct);
    }

    public async Task<ConversationAgentFilterCounts> CountAsync(string? search, CancellationToken ct) =>
        await Agents().AsNoTracking().ApplySearch(search, agent => agent.Name).GroupBy(_ => 1)
            .Select(group => new ConversationAgentFilterCounts(group.Count(), group.Count(agent => agent.IsActive),
                group.Count(agent => !agent.IsActive))).SingleOrDefaultAsync(ct) ?? new(0, 0, 0);

    public async Task<IReadOnlyList<ConversationAgentIdentity>> ReadIdentitiesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct) =>
        await Identities(Agents().AsNoTracking().Where(agent => ids.Contains(agent.Id))).ToArrayAsync(ct);

    public Task<bool> HasMultipleActiveAsync(CancellationToken ct) =>
        Agents().AsNoTracking().Where(agent => agent.IsActive).OrderBy(agent => agent.Id).Skip(1).AnyAsync(ct);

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

    private IQueryable<AssistantAgent> Agents()
    {
        var tenantId = tenant.RequiredTenantId;
        return context.Set<AssistantAgent>().Where(agent => agent.TenantId == tenantId);
    }

    private static IQueryable<ConversationAgentIdentity> Identities(IQueryable<AssistantAgent> agents) =>
        agents.Select(agent => new ConversationAgentIdentity(agent.Id, agent.Name, agent.IsPrimary, agent.IsActive));

    private sealed class AgentListRow
    {
        public required Guid Id { get; init; }
        public required string Name { get; init; }
        public required bool IsPrimary { get; init; }
        public required bool IsActive { get; init; }
    }
}
