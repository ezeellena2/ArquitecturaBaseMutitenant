using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantAudioRepository(ApplicationDbContext context, ITenantContext tenant) : IAssistantAudioRepository
{
    public Task LockRequestAsync(Guid requestId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.AcquireAdvisoryLocksAsync([AdvisoryLockKeys.For(tenant.RequiredTenantId, AssistantAudio.FileUse, requestId.ToString("D"))], ct);
    }

    public Task<AssistantAudio?> FindAsync(Guid requestId, bool forUpdate, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        if (!forUpdate)
            return context.Set<AssistantAudio>().AsNoTracking()
                .SingleOrDefaultAsync(audio => audio.TenantId == tenantId && audio.RequestId == requestId, ct);

        context.RequireTransaction();
        return context.Set<AssistantAudio>().FromSql($"""
            SELECT * FROM tenant."AssistantAudios"
            WHERE "TenantId" = {tenantId} AND "RequestId" = {requestId} FOR UPDATE
            """).SingleOrDefaultAsync(ct);
    }

    public async Task<IReadOnlyList<AssistantAudio>> ListForCleanupAsync(Guid? ownerUserId, Guid? conversationId, DateTime? beforeUtc,
        Guid? after, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var candidates = context.Set<AssistantAudio>().Where(audio => audio.TenantId == tenantId);
        if (ownerUserId is { } owner) candidates = candidates.Where(audio => audio.OwnerUserId == owner);
        if (conversationId is { } conversation) candidates = candidates.Where(audio => audio.ConversationId == conversation);
        if (beforeUtc is { } cutoff) candidates = candidates.Where(audio => audio.ConversationId == null && audio.CreatedAtUtc <= cutoff);
        if (after is { } cursor) candidates = candidates.Where(audio => audio.Id.CompareTo(cursor) > 0);
        return await candidates.AsNoTracking().OrderBy(audio => audio.Id).Take(100).ToListAsync(ct);
    }

    public Task<bool> HasBoundAsync(Guid owner, Guid conversationId, CancellationToken ct) => context.Set<AssistantAudio>().AsNoTracking()
        .AnyAsync(audio => audio.TenantId == tenant.RequiredTenantId && audio.OwnerUserId == owner && audio.ConversationId == conversationId, ct);

    public void AttachToMessage(Guid messageId, Guid requestId) =>
        context.Set<AssistantMessage>().Local.Single(message => message.Id == messageId).AttachAudio(requestId);

    public void Add(AssistantAudio audio) => context.Set<AssistantAudio>().Add(audio);

    public void Remove(AssistantAudio audio) => context.Set<AssistantAudio>().Remove(audio);
}
