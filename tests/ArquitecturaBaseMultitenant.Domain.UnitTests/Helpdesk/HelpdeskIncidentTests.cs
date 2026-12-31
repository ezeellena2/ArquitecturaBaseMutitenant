using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Helpdesk;

/// <summary>Una reapertura pertenece al episodio cerrado y no a una entrega repetida.</summary>
public sealed class HelpdeskIncidentTests
{
    [Fact]
    public void Late_repeats_do_not_reopen_and_a_second_resolution_has_its_own_identity()
    {
        var now = DateTime.UnixEpoch;
        var row = HelpdeskIncident.Create(Guid.CreateVersion7(), "same", now, now, "source", 5, "Exception");
        var first = Guid.CreateVersion7();
        row.Resolve(first, now.AddMinutes(1));
        row.Repeat(now, now.AddMinutes(2), null);
        Assert.Equal(HelpdeskRequestStatus.Resolved, row.Status);
        row.Repeat(now.AddMinutes(3), now.AddMinutes(3), first);
        Assert.Equal(HelpdeskRequestStatus.InProgress, row.Status);
        Assert.Null(row.ClosedAtUtc);
        Assert.Equal(first, row.ReopenedResolution);
        row.Resolve(first, now.AddMinutes(1));
        Assert.Equal(HelpdeskRequestStatus.InProgress, row.Status);
        var second = Guid.CreateVersion7();
        row.Resolve(second, now.AddMinutes(4));
        row.Repeat(now.AddMinutes(5), now.AddMinutes(5), second);
        Assert.Equal(second, row.ReopenedResolution);
        Assert.Equal(4, row.Occurrences);
        Assert.Equal(now, row.OccurredAtUtc);
    }
}
