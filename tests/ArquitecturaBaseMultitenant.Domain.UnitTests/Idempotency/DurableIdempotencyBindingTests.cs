using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Idempotency;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Idempotency;

public sealed class DurableIdempotencyBindingTests
{
    private static readonly DateTime NowUtc = new(2047, 5, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly string SampleHash = new('A', TextLimits.IdempotencyBodyHash);

    [Fact]
    public void Create_initializes_tenant_and_platform_bindings_and_matches_only_identical_route_and_body_hash()
    {
        var ownerId = Guid.CreateVersion7();
        var key = Guid.NewGuid();
        var targetId = Guid.CreateVersion7();

        var tenantBinding = DurableIdempotencyBinding.Create(
            ownerId, key, "whatsapp:chat-file", "/api/organization/whatsapp/customers/conversations/1/attachments", SampleHash, targetId, NowUtc);
        var platformBinding = PlatformDurableIdempotencyBinding.Create(
            ownerId, key, "platform:whatsapp-file", "/api/platform/whatsapp/conversations/1/attachments", SampleHash, targetId, NowUtc);

        Assert.Equal(ownerId, tenantBinding.OwnerUserId);
        Assert.Equal(key, tenantBinding.Key);
        Assert.Equal("whatsapp:chat-file", tenantBinding.Kind);
        Assert.Equal(targetId, tenantBinding.TargetId);
        Assert.Equal(NowUtc, tenantBinding.CreatedAtUtc);
        Assert.True(tenantBinding.Matches(SampleHash, "/api/organization/whatsapp/customers/conversations/1/attachments"));
        Assert.False(tenantBinding.Matches(new string('B', 64), "/api/organization/whatsapp/customers/conversations/1/attachments"));
        Assert.False(tenantBinding.Matches(SampleHash, "/api/organization/whatsapp/internal/conversations/1/attachments"));

        Assert.True(platformBinding.Matches(SampleHash, "/api/platform/whatsapp/conversations/1/attachments"));
    }

    [Fact]
    public void Create_rejects_empty_identifiers_overlong_fields_and_non_utc_timestamps()
    {
        var id = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() => DurableIdempotencyBinding.Create(Guid.Empty, id, "k", "/r", SampleHash, id, NowUtc));
        Assert.Throws<ArgumentException>(() => DurableIdempotencyBinding.Create(id, Guid.Empty, "k", "/r", SampleHash, id, NowUtc));
        Assert.Throws<ArgumentException>(() => DurableIdempotencyBinding.Create(id, id, "k", "/r", SampleHash, Guid.Empty, NowUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DurableIdempotencyBinding.Create(id, id, new string('k', TextLimits.IdempotencyKind + 1), "/r", SampleHash, id, NowUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DurableIdempotencyBinding.Create(id, id, "k", new string('r', TextLimits.IdempotencyRoute + 1), SampleHash, id, NowUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DurableIdempotencyBinding.Create(id, id, "k", "/r", new string('H', TextLimits.IdempotencyBodyHash + 1), id, NowUtc));
        Assert.Throws<ArgumentException>(() =>
            PlatformDurableIdempotencyBinding.Create(id, id, "k", "/r", SampleHash, id, DateTime.SpecifyKind(NowUtc, DateTimeKind.Unspecified)));
    }
}
