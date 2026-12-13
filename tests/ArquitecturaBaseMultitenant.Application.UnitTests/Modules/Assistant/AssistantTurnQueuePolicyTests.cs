using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services;
using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Assistant;

/// <summary>
/// KAN-708: hasta 10 consultas a la vez por organización y hasta 50 con la clave de Plataforma entre todas; la que sobra espera
/// en orden de llegada y sabe cuántas tiene antes.
/// </summary>
public sealed class AssistantTurnQueuePolicyTests
{
    private static readonly AssistantTurnPlaceLimitsRow Limits = new(10, 50);
    private static readonly DateTime NowUtc = new(2026, 12, 13, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_eleventh_of_an_organization_waits_and_counts_the_ones_before_it()
    {
        var place = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(10, 3, 0, 0), Limits, AssistantKeyFunding.OwnKey);

        Assert.False(place.Starts);
        Assert.Equal(3, place.Ahead);
    }

    [Fact]
    public void Older_waiting_turns_go_first_even_with_a_free_place()
    {
        // Liberó un lugar, pero hay una que espera desde antes: la nueva no se le adelanta.
        var place = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(9, 1, 0, 0), Limits, AssistantKeyFunding.OwnKey);

        Assert.False(place.Starts);
        Assert.Equal(1, place.Ahead);
    }

    [Fact]
    public void A_turn_with_room_starts_and_says_whether_another_fits()
    {
        var roomLeft = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(3, 0, 0, 0), Limits, AssistantKeyFunding.OwnKey);
        var lastPlace = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(9, 0, 0, 0), Limits, AssistantKeyFunding.OwnKey);

        Assert.Equal(new AssistantTurnPlace(true, 0, true, false), roomLeft);
        Assert.Equal(new AssistantTurnPlace(true, 0, false, false), lastPlace);
        // Empieza, pero el último lugar es de una más vieja que todavía no se reservó: no despierta a otra.
        var olderInFlight = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(7, 2, 0, 0), Limits, AssistantKeyFunding.OwnKey);
        Assert.Equal(new AssistantTurnPlace(true, 0, false, false), olderInFlight);
    }

    [Fact]
    public void The_platform_key_cap_holds_across_organizations_and_own_keys_do_not_count()
    {
        var full = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(2, 0, 50, 7), Limits, AssistantKeyFunding.PlatformKey);
        var ownKey = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(2, 0, 50, 7), Limits, AssistantKeyFunding.OwnKey);
        var room = AssistantTurnQueuePolicy.Decide(new AssistantTurnLoad(2, 0, 48, 0), Limits, AssistantKeyFunding.PlatformKey);

        Assert.Equal(new AssistantTurnPlace(false, 7, false, false), full);
        Assert.True(ownKey.Starts);
        Assert.Equal(new AssistantTurnPlace(true, 0, true, true), room);
    }

    [Fact]
    public void Only_a_home_turn_that_will_call_the_provider_needs_a_place()
    {
        var pending = Create();
        var stopped = Create();
        stopped.RequestStop();
        var expired = Create(NowUtc.AddSeconds(-1));
        var waitedPastItsDeadline = Create(NowUtc.AddSeconds(-1));
        waitedPastItsDeadline.Wait(NowUtc.AddMinutes(-4));
        var running = Create();
        Assert.True(running.Claim(Guid.NewGuid(), NowUtc, TimeSpan.FromSeconds(10)));
        // La de una copia caída: su lease venció, ya no cuenta como en curso y tiene que volver a pasar la admisión.
        var crashed = Create();
        Assert.True(crashed.Claim(Guid.NewGuid(), NowUtc.AddMinutes(-1), TimeSpan.FromSeconds(10)));

        Assert.True(AssistantTurnQueuePolicy.NeedsPlace(pending, NowUtc));
        Assert.True(AssistantTurnQueuePolicy.NeedsPlace(waitedPastItsDeadline, NowUtc));
        Assert.False(AssistantTurnQueuePolicy.NeedsPlace(stopped, NowUtc));
        Assert.False(AssistantTurnQueuePolicy.NeedsPlace(expired, NowUtc));
        Assert.False(AssistantTurnQueuePolicy.NeedsPlace(running, NowUtc));
        Assert.True(AssistantTurnQueuePolicy.NeedsPlace(crashed, NowUtc));

        // Sin lugar, vuelve a pendiente y en espera, sin el lease de la copia caída.
        crashed.Wait(NowUtc);
        Assert.Equal(AssistantTurnStatus.Pending, crashed.Status);
        Assert.Null(crashed.LeaseId);
        Assert.Equal(NowUtc, crashed.QueuedAtUtc);
    }

    private static AssistantTurnWork Create(DateTime? deadlineAtUtc = null) => AssistantTurnWork.Create(Guid.NewGuid(), Guid.NewGuid(),
        Access.Business, Guid.NewGuid(), TenantKind.Business, "es-AR", "America/Argentina/Buenos_Aires", null, Guid.NewGuid(),
        "fixture-model", "Low", AssistantKeyFunding.OwnKey, NowUtc.AddMinutes(-5), deadlineAtUtc ?? NowUtc.AddMinutes(3));
}
