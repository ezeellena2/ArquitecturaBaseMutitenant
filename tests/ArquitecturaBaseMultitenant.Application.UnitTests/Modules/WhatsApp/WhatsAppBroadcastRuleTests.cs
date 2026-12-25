using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>
/// La regla única de envío de una difusión (KAN-88): la que la crea, la manda, la pausa y dice si se puede reanudar; y la
/// cuenta de las vueltas en que Meta no dice el tope (KAN-109).
/// </summary>
public sealed class WhatsAppBroadcastRuleTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void An_approved_marketing_template_goes_out_by_the_first_connected_number_even_if_an_earlier_one_is_blocked()
    {
        var blocked = Channel(WhatsAppNumberStatus.ReconnectRequired);
        var connected = Channel(WhatsAppNumberStatus.Connected);

        var resolution = WhatsAppBroadcastChannelResolver.Decide(Template(), [blocked, connected], NowUtc);

        Assert.Equal(connected, resolution.Channel);
        Assert.Null(resolution.Error);
        Assert.Null(resolution.PauseReason);
    }

    [Fact]
    public void With_every_number_blocked_the_pause_follows_reconnect_then_restricted_then_payment()
    {
        var payment = Channel(WhatsAppNumberStatus.PaymentMissing);
        var restricted = Channel(WhatsAppNumberStatus.Connected, restrictedUntilUtc: NowUtc.AddHours(3));
        var reconnect = Channel(WhatsAppNumberStatus.ReconnectRequired);

        var byRestriction = WhatsAppBroadcastChannelResolver.Decide(Template(), [payment, restricted], NowUtc);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelRestricted, byRestriction.PauseReason);
        Assert.Equal(restricted, byRestriction.Blocker);
        Assert.Equal(WhatsAppErrors.ConversationNumberRestrictedCode, byRestriction.Error?.Code);

        var byReconnect = WhatsAppBroadcastChannelResolver.Decide(Template(), [payment, restricted, reconnect], NowUtc);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelReconnectRequired, byReconnect.PauseReason);
        Assert.Equal(reconnect, byReconnect.Blocker);
        Assert.Null(byReconnect.Channel);
    }

    [Fact]
    public void A_restriction_that_already_ended_lets_the_number_send()
    {
        var expired = Channel(WhatsAppNumberStatus.Restricted, restrictedUntilUtc: NowUtc.AddMinutes(-1));

        Assert.Equal(expired, WhatsAppBroadcastChannelResolver.Decide(Template(), [expired], NowUtc).Channel);
    }

    [Fact]
    public void A_template_that_meta_is_still_reviewing_pauses_as_unavailable()
    {
        var resolution = WhatsAppBroadcastChannelResolver.Decide(Template(WhatsAppTemplateStatus.Pending),
            [Channel(WhatsAppNumberStatus.Connected)], NowUtc);

        Assert.Null(resolution.Channel);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelUnavailable, resolution.PauseReason);
        Assert.Equal(WhatsAppErrors.TemplateNotApprovedCode, resolution.Error?.Code);
    }

    [Theory]
    [InlineData(WhatsAppTemplateStatus.Rejected)]
    [InlineData(WhatsAppTemplateStatus.Paused)]
    [InlineData(null)]
    public void A_template_that_was_rejected_paused_or_deleted_fails_its_recipients_without_a_pause(WhatsAppTemplateStatus? status)
    {
        var resolution = WhatsAppBroadcastChannelResolver.Decide(status is { } known ? Template(known) : null,
            [Channel(WhatsAppNumberStatus.Connected)], NowUtc);

        Assert.Null(resolution.Channel);
        Assert.Null(resolution.PauseReason);
        Assert.Equal(WhatsAppErrors.TemplateNotApprovedCode, resolution.Error?.Code);
    }

    [Fact]
    public void A_template_that_is_no_longer_marketing_pauses_as_unavailable()
    {
        var recategorized = WhatsAppBroadcastChannelResolver.Decide(Template(category: WhatsAppTemplateCategory.Utility),
            [Channel(WhatsAppNumberStatus.Connected)], NowUtc);

        Assert.Null(recategorized.Channel);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelUnavailable, recategorized.PauseReason);
    }

    [Theory]
    [InlineData(WhatsAppTemplateStatus.Approved)]
    [InlineData(WhatsAppTemplateStatus.Pending)]
    public void An_organization_without_numbers_pauses_whatever_the_template_says(WhatsAppTemplateStatus status)
    {
        // Sin una cuenta vigente la plantilla no figura aprobada en ninguna: lo que falta es el número, no la aprobación.
        var resolution = WhatsAppBroadcastChannelResolver.Decide(Template(status), [], NowUtc);

        Assert.Null(resolution.Channel);
        Assert.Equal(WhatsAppBroadcastPauseReason.ChannelUnavailable, resolution.PauseReason);
        Assert.Equal(WhatsAppErrors.TemplateNotApprovedCode, resolution.Error?.Code);
    }

    [Fact]
    public void The_guard_pauses_a_broadcast_only_after_its_runs_fail_in_a_row()
    {
        var guard = new WhatsAppBroadcastLimitGuard();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        for (var run = 1; run < WhatsAppBroadcastLimitGuard.FailedRunsBeforePause; run++)
        {
            Assert.False(guard.FailedTooOften(first));
            Assert.False(guard.FailedTooOften(second));
        }
        // Meta respondió por la segunda: su cuenta vuelve a cero, y la de la primera sigue.
        guard.Forget(second);
        Assert.True(guard.FailedTooOften(first));
        Assert.False(guard.FailedTooOften(second));
        // Pausada, la primera empieza de cero si vuelve a salir.
        Assert.False(guard.FailedTooOften(first));
    }

    private static WhatsAppTemplateRow Template(WhatsAppTemplateStatus status = WhatsAppTemplateStatus.Approved,
        WhatsAppTemplateCategory category = WhatsAppTemplateCategory.Marketing) =>
        new(Guid.NewGuid(), "Promo", "promo", "es-AR", "es_AR", category, true, "Hola", [], status, null, NowUtc, 1);

    private static WhatsAppBroadcastChannelRow Channel(WhatsAppNumberStatus status, DateTime? restrictedUntilUtc = null) =>
        new(Guid.NewGuid(), "pn" + Guid.NewGuid().ToString("N")[..8], "+54 9 11 5555-0000", status, restrictedUntilUtc, false, [1, 2, 3]);
}
