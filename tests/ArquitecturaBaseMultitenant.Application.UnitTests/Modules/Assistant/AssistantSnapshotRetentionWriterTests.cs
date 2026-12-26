using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

public sealed class AssistantSnapshotRetentionWriterTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTime CreatedAtUtc = new(2026, 10, 11, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Account_deletion_removes_owned_bindings_and_only_the_content_of_other_owners()
    {
        var userId = Guid.CreateVersion7();
        var owned = Operation(userId);
        var other = Operation(Guid.CreateVersion7(), userId);
        var repository = new CleanupRepository { AccountOperations = [owned, other] };
        await new AssistantSnapshotRetentionWriter(repository).PurgeAccountAsync(userId, Ct);
        Assert.Equal(new[] { owned }, repository.RemovedOperations);
        Assert.Null(other.SnapshotJson);
        Assert.Equal("hash", other.BodyHash);
        Assert.Equal(new[] { owned.Id, other.Id }, repository.RemovedIndices);
    }

    private static PlatformAssistantDurableOperation Operation(Guid owner, Guid? subject = null) =>
        PlatformAssistantDurableOperation.Create(owner, Guid.CreateVersion7(), "hash", "/quick", Guid.CreateVersion7(),
            "assistant.quick", 200, null, "{}", "fixture", CreatedAtUtc, [subject ?? Guid.CreateVersion7()]);

    private sealed class CleanupRepository : IAssistantSnapshotRetentionRepository
    {
        internal IReadOnlyList<AssistantDurableOperationBase> AccountOperations { get; set; } = [];
        internal List<Guid> RemovedIndices { get; } = [];
        internal List<AssistantDurableOperationBase> RemovedOperations { get; } = [];
        public Task<IReadOnlyList<AssistantSnapshotRetentionCandidate>> ListExpiredAsync(DateTime nowUtc, int limit, CancellationToken ct,
            AssistantSnapshotRetentionCandidate? after = null) => throw new NotSupportedException();
        public Task<int> PurgeExpiredAsync(IReadOnlyCollection<Guid> operationIds, DateTime nowUtc, CancellationToken ct) => throw new NotSupportedException();
        public Task RemoveIndicesAsync(IReadOnlyList<Guid> operationIds, CancellationToken ct) { RemovedIndices.AddRange(operationIds); return Task.CompletedTask; }
        public Task<IReadOnlyList<AssistantDurableOperationBase>> LockAccountOperationsAsync(Guid userId, CancellationToken ct) => Task.FromResult(AccountOperations);
        public void RemoveOperation(AssistantDurableOperationBase operation) => RemovedOperations.Add(operation);
    }
}
