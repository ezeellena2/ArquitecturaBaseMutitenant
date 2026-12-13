using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

/// <summary>KAN-708: la consulta que espera su lugar no pierde su plazo mientras espera.</summary>
public sealed class AssistantTurnWaitTests
{
    private static readonly DateTime Created = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Waiting_keeps_the_first_instant_and_waking_shifts_the_deadline_by_what_it_waited()
    {
        var work = Create();
        work.Wait(Created.AddSeconds(1));
        work.Wait(Created.AddSeconds(30));

        Assert.Equal(Created.AddSeconds(1), work.QueuedAtUtc);
        Assert.Equal(AssistantTurnStatus.Pending, work.Status);
        Assert.Null(work.LeaseId);

        work.Wake(Created.AddMinutes(5).AddSeconds(1));

        Assert.Null(work.QueuedAtUtc);
        Assert.Equal(Created.AddMinutes(8), work.DeadlineAtUtc);
        work.Wake(Created.AddMinutes(9));
        Assert.Equal(Created.AddMinutes(8), work.DeadlineAtUtc);
    }

    [Fact]
    public void Claiming_a_waiting_turn_wakes_it_and_finishing_clears_the_wait()
    {
        var work = Create();
        work.Wait(Created);
        Assert.True(work.Claim(Guid.NewGuid(), Created.AddMinutes(1), TimeSpan.FromSeconds(10)));

        Assert.Null(work.QueuedAtUtc);
        Assert.Equal(Created.AddMinutes(4), work.DeadlineAtUtc);

        var other = Create();
        other.Wait(Created);
        other.Finish("Stopped");
        Assert.Null(other.QueuedAtUtc);
        other.Wait(Created.AddMinutes(1));
        Assert.Null(other.QueuedAtUtc);
    }

    [Fact]
    public void Wait_and_wake_require_utc()
    {
        var work = Create();
        Assert.Throws<ArgumentException>(() => work.Wait(DateTime.SpecifyKind(Created, DateTimeKind.Local)));
        Assert.Throws<ArgumentException>(() => work.Wake(DateTime.SpecifyKind(Created, DateTimeKind.Unspecified)));
    }

    private static AssistantTurnWork Create() => AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(), Access.Business, Guid.NewGuid(),
        TenantKind.Business, "es-AR", "America/Argentina/Buenos_Aires", null, Guid.NewGuid(), "fixture-model", "Low",
        AssistantKeyFunding.OwnKey, Created, Created.AddMinutes(3));
}
