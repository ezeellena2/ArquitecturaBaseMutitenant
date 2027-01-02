using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>
/// Las propuestas de las acciones: las de la organización del claim, con RLS, y las de un operador, en su tabla de Plataforma.
/// Cada lectura mira además al dueño de la conversación. Plataforma nunca lee las de una organización, ni al revés.
/// </summary>
internal sealed class AssistantProposalRepository(ApplicationDbContext db, ITenantContext tenant) : IAssistantProposalRepository
{
    public async Task<AssistantProposalBase?> FindAsync(Guid owner, Access access, Guid id, CancellationToken ct) => access == Access.Platform
        ? await OwnedByOperator(owner).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct)
        : await Owned(owner, access).AsNoTracking().SingleOrDefaultAsync(row => row.Id == id, ct);

    public async Task<AssistantProposalBase?> LockAsync(Guid owner, Access access, Guid id, CancellationToken ct)
    {
        db.RequireTransaction();
        // Bloqueada la fila, se confirma que la conversación sea de su dueño y de su acceso; la instancia es la misma, seguida.
        if (access == Access.Platform)
        {
            var mine = await db.Set<PlatformAssistantProposal>().FromSqlInterpolated($"""
                SELECT *, xmin FROM platform."PlatformAssistantProposals"
                WHERE "Id" = {id} AND "OwnerUserId" = {owner}
                FOR UPDATE
                """).ToArrayAsync(ct);
            return mine.Length == 0 ? null : await OwnedByOperator(owner).SingleOrDefaultAsync(row => row.Id == id, ct);
        }
        var tenantId = tenant.RequiredTenantId;
        // Una operación anterior del mismo ámbito pudo dejarla seguida con una versión vieja: el lock tiene que devolver la de ahora.
        foreach (var seen in db.ChangeTracker.Entries<AssistantProposal>().Where(entry => entry.Entity.Id == id && entry.State == EntityState.Unchanged).ToArray())
            seen.State = EntityState.Detached;
        var locked = await db.Set<AssistantProposal>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."AssistantProposals"
            WHERE "TenantId" = {tenantId} AND "Id" = {id} AND "OwnerUserId" = {owner}
            FOR UPDATE
            """).ToArrayAsync(ct);
        return locked.Length == 0 ? null : await Owned(owner, access).SingleOrDefaultAsync(row => row.Id == id, ct);
    }

    public async Task<IReadOnlyList<Guid>> ListSubjectsAsync(AssistantProposalBase proposal, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        if (proposal is not AssistantProposal local)
            return await db.Set<PlatformAssistantMessage>().AsNoTracking()
                .Where(row => row.ConversationId == proposal.ConversationId && row.Id == proposal.MessageId)
                .Select(row => row.SubjectUserIds).SingleOrDefaultAsync(ct) ?? [];
        return await db.Set<AssistantMessage>().AsNoTracking()
            .Where(row => row.TenantId == local.TenantId && row.ConversationId == local.ConversationId && row.Id == local.MessageId)
            .Select(row => row.SubjectUserIds).SingleOrDefaultAsync(ct) ?? [];
    }

    public async Task<IReadOnlyList<AssistantProposalBase>> ListByMessagesAsync(Guid owner, Access access, Guid conversationId,
        IReadOnlyList<Guid> messageIds, CancellationToken ct)
    {
        if (messageIds.Count == 0) return [];
        return access == Access.Platform
            ? await OwnedByOperator(owner).AsNoTracking()
                .Where(row => row.ConversationId == conversationId && messageIds.Contains(row.MessageId)).ToArrayAsync(ct)
            : await Owned(owner, access).AsNoTracking()
                .Where(row => row.ConversationId == conversationId && messageIds.Contains(row.MessageId)).ToArrayAsync(ct);
    }

    public Task<bool> ExistsForMessageAsync(Access access, Guid conversationId, Guid messageId, CancellationToken ct) => access == Access.Platform
        ? db.Set<PlatformAssistantProposal>().AsNoTracking()
            .AnyAsync(row => row.ConversationId == conversationId && row.MessageId == messageId, ct)
        : db.Set<AssistantProposal>().AsNoTracking().AnyAsync(row => row.TenantId == tenant.RequiredTenantId
            && row.ConversationId == conversationId && row.MessageId == messageId, ct);

    public async Task<IReadOnlyList<AssistantProposalBase>> LockNewAsync(Access access, Guid conversationId, IReadOnlyCollection<string> kinds,
        CancellationToken ct)
    {
        db.RequireTransaction();
        var state = nameof(AssistantProposalStatus.New);
        var wanted = kinds.ToArray();
        // El lock espera al intento que la tiene (attempts la toma FOR UPDATE) y la fila vuelve como quedó: con su xmin de
        // ahora, el UPDATE de Replace no choca. En orden de id, así dos turnos no se cruzan.
        if (access == Access.Platform)
            return await db.Set<PlatformAssistantProposal>().FromSqlInterpolated($"""
                SELECT *, xmin FROM platform."PlatformAssistantProposals"
                WHERE "ConversationId" = {conversationId} AND "Kind" = ANY ({wanted}) AND "State" = {state}
                ORDER BY "Id"
                FOR NO KEY UPDATE
                """).ToArrayAsync(ct);
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<AssistantProposal>().FromSqlInterpolated($"""
            SELECT *, xmin FROM tenant."AssistantProposals"
            WHERE "TenantId" = {tenantId} AND "ConversationId" = {conversationId} AND "Kind" = ANY ({wanted}) AND "State" = {state}
            ORDER BY "Id"
            FOR NO KEY UPDATE
            """).ToArrayAsync(ct);
    }

    public void Add(AssistantProposalBase proposal)
    {
        db.RequireTransaction();
        db.Add(proposal);
    }

    // Solo el dueño, en una conversación suya y de su acceso.
    private IQueryable<AssistantProposal> Owned(Guid owner, Access access)
    {
        var tenantId = tenant.RequiredTenantId;
        return db.Set<AssistantProposal>().Where(row => row.TenantId == tenantId && row.OwnerUserId == owner
            && db.Set<AssistantConversation>().Any(parent => parent.TenantId == row.TenantId && parent.Id == row.ConversationId
                && parent.OwnerUserId == owner && parent.Access == access));
    }

    private IQueryable<PlatformAssistantProposal> OwnedByOperator(Guid owner) =>
        db.Set<PlatformAssistantProposal>().Where(row => row.OwnerUserId == owner
            && db.Set<PlatformAssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner));
}
