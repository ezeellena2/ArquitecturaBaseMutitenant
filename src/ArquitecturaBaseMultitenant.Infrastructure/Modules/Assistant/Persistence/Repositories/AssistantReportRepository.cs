using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>Los reportes de los mensajes en la organización del claim: RLS, la organización y el dueño de la conversación.</summary>
internal sealed class AssistantReportRepository(ApplicationDbContext db, ITenantContext tenant) : IAssistantReportRepository
{
    public Task<AssistantReport?> FindAsync(Guid owner, Access access, Guid id, CancellationToken ct)
    {
        // Plataforma no tiene reportes de organización.
        if (access == Access.Platform) return Task.FromResult<AssistantReport?>(null);
        var tenantId = tenant.RequiredTenantId;
        return db.Set<AssistantReport>().AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == id && row.OwnerUserId == owner
            && db.Set<AssistantConversation>().Any(parent => parent.TenantId == row.TenantId && parent.Id == row.ConversationId
                && parent.OwnerUserId == owner && parent.Access == access), ct);
    }

    public Task<bool> ExistsForMessageAsync(Guid conversationId, Guid messageId, CancellationToken ct) =>
        db.Set<AssistantReport>().AsNoTracking().AnyAsync(row => row.TenantId == tenant.RequiredTenantId
            && row.ConversationId == conversationId && row.MessageId == messageId, ct);

    public void Add(AssistantReport report)
    {
        db.RequireTransaction();
        db.Add(report);
    }
}
