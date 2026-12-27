using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Infrastructure.Modules.WhatsApp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Hosting;

/// <summary>Los rescates de WhatsApp que se dejan guardada su vuelta de una hora después.</summary>
public sealed partial class BackgroundWakeupBootstrapTests
{
    [Fact]
    public Task The_waiting_notices_look_once_more_an_hour_later_and_not_twice() =>
        AssertKeepsItsOwnLaterSignalAsync<WhatsAppWaitingNoticeSafetyNetParticipant, RecheckWhatsAppWaitingNotices>();

    [Fact]
    public Task The_broadcasts_look_once_more_an_hour_later_and_not_twice() =>
        AssertKeepsItsOwnLaterSignalAsync<WhatsAppBroadcastSafetyNetParticipant, RecheckWhatsAppBroadcasts>();

    [Fact]
    public Task The_retirement_of_forms_looks_once_more_an_hour_later_and_not_twice() =>
        AssertKeepsItsOwnLaterSignalAsync<WhatsAppFlowRetirementSafetyNetParticipant, CheckWhatsAppFlowDeprecation>();
}
