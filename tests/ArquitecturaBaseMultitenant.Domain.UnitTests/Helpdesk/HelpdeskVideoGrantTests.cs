using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>H6. Cada renovación arranca sin partes. Un archivo terminado pasa al pedido una sola vez.</summary>
public sealed class HelpdeskVideoGrantTests
{
    private static readonly DateTime StartUtc = new(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly Guid user = Guid.CreateVersion7();
    private readonly Guid period = Guid.CreateVersion7();

    [Fact]
    public void A_renewal_keeps_the_chain_but_not_the_manifest()
    {
        var original = Issue();
        var firstPart = HelpdeskVideoBlock.Create(original, 0, 12, "first");
        Assert.Throws<ArgumentException>(() => Issue(original, StartUtc.AddSeconds(1)));
        var next = Issue(original, original.ExpiresAtUtc);
        Assert.Equal(original.Id, next.ChainId);
        Assert.NotEqual(firstPart.GrantId, next.Id);
        Assert.Equal(1, next.Revision);
        Assert.Null(next.CompletedFileId);
        Assert.Throws<ArgumentException>(() => firstPart.Replace(next, 12, "second"));
        Assert.Equal("first", firstPart.BlockKey);
    }

    [Fact]
    public void A_renewal_cannot_cross_period_account_size_or_retention()
    {
        var original = Issue();
        Assert.Throws<ArgumentException>(() => Issue(original, owner: Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(() => Issue(original, membership: Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(() => Issue(original, bytes: 13));
        Assert.Throws<ArgumentException>(() => Issue(original, original.ExpiresAtUtc + HelpdeskVideoGrant.Retention));
    }

    [Fact]
    public void Completion_seals_the_manifest_and_only_one_request_can_consume_it()
    {
        var grant = Issue();
        var block = HelpdeskVideoBlock.Create(grant, 0, 12, "first");
        block.Replace(grant, 12, "second");
        Assert.Equal("second", block.BlockKey);
        Assert.Null(grant.Consume(StartUtc));
        var file = Guid.CreateVersion7();
        grant.Complete(file);
        Assert.Throws<InvalidOperationException>(() => block.Replace(grant, 12, "third"));
        Assert.Throws<InvalidOperationException>(() => grant.Complete(Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(() => Issue(grant));
        Assert.Equal(file, grant.Consume(grant.ExpiresAtUtc.AddMinutes(1)));
        Assert.Null(grant.CompletedFileId);
        Assert.Null(grant.Consume(grant.ExpiresAtUtc.AddMinutes(2)));
        Assert.Throws<InvalidOperationException>(() => grant.Complete(Guid.CreateVersion7()));
        Assert.Throws<ArgumentException>(() => Issue(grant));
    }

    [Fact]
    public void The_file_stays_pending_cleanup_after_the_attachment_window()
    {
        var grant = Issue();
        var file = Guid.CreateVersion7();
        grant.Complete(file);
        Assert.Null(grant.Consume(grant.ExpiresAtUtc + HelpdeskVideoGrant.Retention));
        Assert.Equal(file, grant.CompletedFileId);
    }

    private HelpdeskVideoGrant Issue(HelpdeskVideoGrant? previous = null, DateTime? atUtc = null,
        Guid? owner = null, Guid? membership = null, long bytes = 12)
    {
        var nowUtc = atUtc ?? previous?.ExpiresAtUtc ?? StartUtc;
        return HelpdeskVideoGrant.Create(Guid.CreateVersion7(), owner ?? user, membership ?? period, bytes,
            nowUtc, nowUtc + HelpdeskVideoGrant.Lifetime, previous);
    }
}
