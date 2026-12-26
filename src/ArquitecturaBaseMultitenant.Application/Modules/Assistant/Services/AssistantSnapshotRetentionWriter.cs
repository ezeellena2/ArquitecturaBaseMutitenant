using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;

namespace ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;

/// <summary>Snapshot policy runs inside the caller's transaction after technical locks.</summary>
internal sealed class AssistantSnapshotRetentionWriter(IAssistantSnapshotRetentionRepository repository)
{
    internal async Task PurgeAccountAsync(Guid userId, CancellationToken ct)
    {
        var rows = await repository.LockAccountOperationsAsync(userId, ct);
        foreach (var row in rows)
        {
            if (row.OwnerUserId == userId) repository.RemoveOperation(row);
            else row.RemoveContent();
        }
        await repository.RemoveIndicesAsync(rows.Select(row => row.Id).ToArray(), ct);
    }
}
