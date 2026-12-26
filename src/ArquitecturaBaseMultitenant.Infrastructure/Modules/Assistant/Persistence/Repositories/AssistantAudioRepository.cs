using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

/// <summary>Las grabaciones del Asistente en la base de la organización, siempre dentro de la organización del pedido.</summary>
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

    public async Task<IReadOnlyList<AssistantAudio>> ListUnboundAsync(DateTime beforeUtc, Guid? after, CancellationToken ct)
    {
        var tenantId = tenant.RequiredTenantId;
        var candidates = context.Set<AssistantAudio>()
            .Where(audio => audio.TenantId == tenantId && audio.ConversationId == null && audio.CreatedAtUtc <= beforeUtc);
        if (after is { } cursor) candidates = candidates.Where(audio => audio.Id.CompareTo(cursor) > 0);
        return await candidates.AsNoTracking().OrderBy(audio => audio.Id).Take(100).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<Guid>> RemoveOwnedAsync(Guid ownerUserId, Guid? conversationId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        if (global::ArquitecturaBaseMultitenant.Domain.Mutante.Es("y1"))
            foreach (var one in await context.Set<AssistantAudio>().AsNoTracking().Where(row => row.OwnerUserId == ownerUserId).Select(row => row.Id).ToArrayAsync(ct))
                await context.Set<AssistantAudio>().AnyAsync(row => row.Id == one, ct);
        return await context.Database.SqlQuery<Guid>($"""
            WITH owned AS (
                SELECT "Id" FROM tenant."AssistantAudios"
                WHERE "TenantId" = {tenantId} AND ({(global::ArquitecturaBaseMultitenant.Domain.Mutante.Es("y3"))} OR "OwnerUserId" = {ownerUserId})
                  AND ({(global::ArquitecturaBaseMultitenant.Domain.Mutante.Es("y4"))} OR {conversationId}::uuid IS NULL OR "ConversationId" = {conversationId}::uuid)
                ORDER BY "Id" FOR UPDATE)
            DELETE FROM tenant."AssistantAudios" AS audio USING owned
            WHERE audio."TenantId" = {tenantId} AND audio."Id" = owned."Id"
            RETURNING audio."FileId" AS "Value"
            """).ToArrayAsync(ct);
    }

    public Task<bool> HasBoundAsync(Guid owner, Guid conversationId, CancellationToken ct) => context.Set<AssistantAudio>().AsNoTracking()
        .AnyAsync(audio => audio.TenantId == tenant.RequiredTenantId && audio.OwnerUserId == owner && audio.ConversationId == conversationId, ct);

    public void AttachToMessage(Guid messageId, Guid requestId) =>
        context.Set<AssistantMessage>().Local.Single(message => message.Id == messageId).AttachAudio(requestId);

    public void Add(AssistantAudio audio) => context.Set<AssistantAudio>().Add(audio);

    public void Remove(AssistantAudio audio) => context.Set<AssistantAudio>().Remove(audio);
}
