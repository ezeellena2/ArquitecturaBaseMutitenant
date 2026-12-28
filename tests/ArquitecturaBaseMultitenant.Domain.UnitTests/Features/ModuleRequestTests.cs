using ArquitecturaBaseMultitenant.Domain.Features;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Features;

/// <summary>Solo el pedido cancelado se puede reabrir. Una decisión es definitiva.</summary>
public sealed class ModuleRequestTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 28, 15, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Reopening_after_one_thousand_cancellations_keeps_the_id_and_updates_the_requester()
    {
        var row = ModuleRequest.Create(Guid.NewGuid(), "widgets", Guid.NewGuid(), NowUtc);
        var id = row.Id;
        Assert.Equal(ModuleRequestErrors.AlreadyPending, row.Reopen(Guid.NewGuid(), NowUtc).Error);
        var next = Guid.NewGuid();
        for (var index = 1; index <= 1000; index++)
        {
            Assert.True(row.Cancel().IsSuccess);
            Assert.Equal(ModuleRequestErrors.NotPending, row.Approve(next, NowUtc, "Tarde", null).Error);
            Assert.True(row.Reopen(next, NowUtc.AddMinutes(index)).IsSuccess);
        }
        Assert.Equal((id, next, NowUtc.AddMinutes(1000)), (row.Id, row.RequestedByUserId, row.RequestedAtUtc));
        Assert.Equal(ModuleRequestState.Pending, row.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Decision_is_terminal_and_only_rejection_has_a_public_reason(bool approve)
    {
        var row = ModuleRequest.Create(Guid.NewGuid(), "widgets", Guid.NewGuid(), NowUtc);
        var actor = Guid.NewGuid();
        var at = NowUtc.AddSeconds(1);
        var end = new DateOnly(2027, 1, 31);
        var result = approve ? row.Approve(actor, at, "Interno", end) : row.Reject(actor, at, "Público");
        Assert.True(result.IsSuccess);
        Assert.Equal(ModuleRequestErrors.NotPending, row.Cancel().Error);
        Assert.Equal(ModuleRequestErrors.NotPending, row.Reopen(actor, at).Error);
        Assert.Equal(ModuleRequestErrors.NotPending, row.Reject(actor, at, "Otra").Error);
        Assert.Equal(approve ? ModuleRequestState.Approved : ModuleRequestState.Rejected, row.State);
        Assert.Equal(actor, row.DecidedByUserId);
        Assert.Equal(at, row.DecidedAtUtc);
        Assert.Equal(approve ? "Interno" : null, row.Reason);
        Assert.Equal(approve ? null : "Público", row.PublicReason);
        Assert.Equal<DateOnly?>(approve ? end : null, row.ExpiresOn);
    }
}
