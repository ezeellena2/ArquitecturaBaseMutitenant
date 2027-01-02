using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>
/// Los reportes de los mensajes: los de la organización del claim, con RLS, y los de un operador, en su tabla de Plataforma. Cada
/// lectura mira además al dueño de la conversación.
/// </summary>
internal sealed class AssistantReportRepository(ApplicationDbContext db, ITenantContext tenant) : IAssistantReportRepository
{
    public async Task<AssistantReportBase?> FindAsync(Guid owner, Access access, Guid id, CancellationToken ct)
    {
        if (access == Access.Platform)
            return await db.Set<PlatformAssistantReport>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == id && row.OwnerUserId == owner
                && db.Set<PlatformAssistantConversation>().Any(parent => parent.Id == row.ConversationId && parent.OwnerUserId == owner), ct);
        var tenantId = tenant.RequiredTenantId;
        return await db.Set<AssistantReport>().AsNoTracking().SingleOrDefaultAsync(row => row.TenantId == tenantId && row.Id == id && row.OwnerUserId == owner
            && db.Set<AssistantConversation>().Any(parent => parent.TenantId == row.TenantId && parent.Id == row.ConversationId
                && parent.OwnerUserId == owner && parent.Access == access), ct);
    }

    public Task<bool> ExistsForMessageAsync(Access access, Guid conversationId, Guid messageId, CancellationToken ct) => access == Access.Platform
        ? db.Set<PlatformAssistantReport>().AsNoTracking()
            .AnyAsync(row => row.ConversationId == conversationId && row.MessageId == messageId, ct)
        : db.Set<AssistantReport>().AsNoTracking().AnyAsync(row => row.TenantId == tenant.RequiredTenantId
            && row.ConversationId == conversationId && row.MessageId == messageId, ct);

    public void Add(AssistantReportBase report)
    {
        db.RequireTransaction();
        db.Add(report);
    }
}
