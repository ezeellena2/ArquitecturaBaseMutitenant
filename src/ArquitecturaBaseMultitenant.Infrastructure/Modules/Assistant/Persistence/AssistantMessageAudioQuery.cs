using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace ArquitecturaBaseMultitenant.Infrastructure.Modules.Assistant.Persistence;

internal static class AssistantMessageAudioQuery
{
    internal static async Task<IReadOnlyDictionary<Guid, AssistantMessageAudioResponse>> ListAsync(ApplicationDbContext context,
        Guid tenantId, Guid owner, Guid conversationId, Guid[] requestIds, CancellationToken ct)
    {
        if (requestIds.Length == 0) return new Dictionary<Guid, AssistantMessageAudioResponse>();
        return await context.Set<AssistantAudio>().AsNoTracking()
            .Where(row => row.TenantId == tenantId && row.OwnerUserId == owner && row.ConversationId == conversationId
                && row.State == AssistantAudioState.Ready && requestIds.Contains(row.RequestId) && row.Transcript != null)
            .Select(row => new AssistantMessageAudioResponse(row.RequestId, row.Transcript!))
            .ToDictionaryAsync(row => row.RequestId, ct);
    }
}
