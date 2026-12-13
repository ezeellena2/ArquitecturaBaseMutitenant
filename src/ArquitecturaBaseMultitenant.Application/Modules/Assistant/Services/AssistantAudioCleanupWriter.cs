using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

internal sealed class AssistantAudioCleanupWriter(IAssistantAudioRepository repository, AssistantAudioWriter writer)
{
    internal Task RemoveConversationAsync(Guid owner, Guid conversationId, CancellationToken ct) =>
        RemoveOwnedAsync(owner, conversationId, ct);

    internal Task RemoveAccountAsync(Guid owner, CancellationToken ct) => RemoveOwnedAsync(owner, null, ct);

    private async Task RemoveOwnedAsync(Guid owner, Guid? conversationId, CancellationToken ct)
    {
        Guid? after = null;
        while (true)
        {
            var rows = await repository.ListForCleanupAsync(owner, conversationId, null, after, ct);
            if (rows.Count == 0) return;
            foreach (var candidate in rows)
            {
                var row = await repository.FindAsync(candidate.RequestId, true, ct);
                if (row is not null && row.Id == candidate.Id && row.OwnerUserId == owner
                    && (conversationId is null || row.ConversationId == conversationId))
                    await writer.RemoveAsync(row, ct);
            }
            after = rows[^1].Id;
        }
    }

    internal async Task<int> RemoveUnboundAsync(Guid requestId, DateTime beforeUtc, CancellationToken ct)
    {
        if (await repository.FindAsync(requestId, true, ct) is not { ConversationId: null } row || row.CreatedAtUtc > beforeUtc) return 0;
        await writer.RemoveAsync(row, ct);
        return 1;
    }
}
