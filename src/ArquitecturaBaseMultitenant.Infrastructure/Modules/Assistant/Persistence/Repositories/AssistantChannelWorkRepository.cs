using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence.Extensions;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence.Repositories;

internal sealed class AssistantChannelWorkRepository(ApplicationDbContext context, ITenantContext tenant) : IAssistantChannelWorkRepository
{
    public Task<AssistantChannelExpiryRow?> FindExpiredAsync(Guid turnId, DateTime nowUtc, CancellationToken ct)
    {
        if (tenant.TenantId is not null) throw new InvalidOperationException("Channel turn discovery requires global scope.");
        return context.Set<AssistantTurnWork>().AsNoTracking().Where(work => work.Id == turnId
                && work.ChannelId != null && work.ScopeTenantId != null && work.ChannelConversationId != null
                && (work.EngineVersion == AssistantTurnWork.ChannelEngineVersion || work.EngineVersion == AssistantTurnWork.ChannelAuthoringEngineVersion)
                && work.DeadlineAtUtc <= nowUtc
                && (work.Status == AssistantTurnStatus.Pending || work.Status == AssistantTurnStatus.Running))
            .Select(work => new AssistantChannelExpiryRow(work.Id, work.ScopeTenantId!.Value, work.ChannelId!.Value, work.ChannelConversationId!.Value))
            .SingleOrDefaultAsync(ct);
    }

    public Task LockAsync(Guid channelId, Guid conversationId, CancellationToken ct)
    {
        context.RequireTransaction();
        return context.AcquireAdvisoryLocksAsync(
            [AdvisoryLockKeys.For(tenant.RequiredTenantId, "assistant-channel", $"{channelId:D}:{conversationId:D}")], ct);
    }

    public Task<AssistantTurnWork?> FindActiveAsync(Guid channelId, Guid conversationId, CancellationToken ct)
    {
        context.RequireTransaction();
        var tenantId = tenant.RequiredTenantId;
        return context.Set<AssistantTurnWork>().SingleOrDefaultAsync(work => work.ScopeTenantId == tenantId
            && work.ChannelId == channelId && work.ChannelConversationId == conversationId
            && (work.Status == AssistantTurnStatus.Pending || work.Status == AssistantTurnStatus.Running), ct);
    }
}
