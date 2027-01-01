using System.Globalization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Features;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Organization;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

/// <summary>A qué hora se vuelve a probar lo que recibió una organización en pausa (E10-H, K1), y con qué señal.</summary>
public sealed class WhatsAppInboundRetryWriterTests
{
    private static readonly DateTime Day = new(2026, 12, 26, 0, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // En una hora justa espera la vuelta entera: nunca vuelve en el momento.
    [Theory]
    [InlineData(TenantAvailabilityState.Available, "12:07:30.2500000", "12:08:00")]
    [InlineData(TenantAvailabilityState.Maintenance, "12:07:30.2500000", "12:15:00")]
    [InlineData(TenantAvailabilityState.Maintenance, "12:15:00", "12:30:00")]
    [InlineData(TenantAvailabilityState.DataUnavailable, "12:07:30.2500000", "12:08:00")]
    [InlineData(TenantAvailabilityState.DataUnavailable, "23:59:59.9999999", "1.00:00:00")]
    public async Task A_paused_organization_is_tried_again_at_the_next_round_of_its_wait(TenantAvailabilityState state, string now, string resumesAt)
    {
        var nowUtc = Day + TimeSpan.Parse(now, CultureInfo.InvariantCulture);
        var resumeAtUtc = Day + TimeSpan.Parse(resumesAt, CultureInfo.InvariantCulture);
        var message = WhatsAppMessage.Create("pausa", "wamid.pausa", WhatsAppMessage.InboundEventType, WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, nowUtc, nowUtc);
        var claim = new WhatsAppInboundClaim(message.Id, Guid.CreateVersion7(), Guid.CreateVersion7());
        Assert.True(message.TryLease(claim.LeaseId, nowUtc, TimeSpan.FromMinutes(2)));
        var moved = new List<object?>();
        var delayed = new List<bool>();
        var signals = new List<(object? Signal, object? Delay)>();
        var clock = new FakeTimeProvider(new DateTimeOffset(nowUtc));
        var writer = new WhatsAppInboundRetryWriter(
            InterfaceStub.Of<IWhatsAppMessageRepository>(new()
            {
                [nameof(IWhatsAppMessageRepository.GetForUpdateAsync)] = _ => Task.FromResult<WhatsAppMessage?>(message),
                [nameof(IWhatsAppMessageRepository.HasPostponedToAsync)] = _ => Task.FromResult(false),
                [nameof(IWhatsAppMessageRepository.PostponeReadyAsync)] = args =>
                {
                    moved.Add(args[3]);
                    delayed.Add(Assert.IsType<bool>(args[5]));
                    return Task.CompletedTask;
                },
            }),
            new InboundSettings(),
            InterfaceStub.Of<ITenantFeatureRepository>(new() { [nameof(ITenantFeatureRepository.LockAsync)] = _ => Task.CompletedTask }),
            new WhatsAppModulePolicy(null!, null!, null!, null!, clock, InterfaceStub.Of<IFeatureEmergencySwitch>(new()
            {
                [nameof(IFeatureEmergencySwitch.IsDisabled)] = _ => state == TenantAvailabilityState.Available,
            })),
            InterfaceStub.Of<ITenantAvailability>(new()
            {
                [nameof(ITenantAvailability.GetAsync)] = _ => Task.FromResult(new TenantAvailability(state, 0)),
            }),
            InterfaceStub.Of<IMessageQueue>(new()
            {
                [nameof(IMessageQueue.SendAsync)] = args =>
                {
                    signals.Add((args[0], args[1]));
                    return Task.CompletedTask;
                },
            }),
            clock);

        await writer.PostponePausedAsync(claim, Assert.NotNull(await writer.FindPauseAsync(claim, Ct)), Ct);

        var technical = state != TenantAvailabilityState.DataUnavailable;
        Assert.Equal(technical, message.DeferredForPause == true);
        Assert.Equal(technical, Assert.Single(delayed));
        Assert.Equal(0, message.Attempts);
        Assert.Equal(resumeAtUtc, message.NextAttemptAtUtc);
        Assert.Equal(resumeAtUtc, Assert.Single(moved));
        var (signal, delay) = Assert.Single(signals);
        Assert.Equal(new DrainWhatsAppInbound(null, claim.OrganizationId, resumeAtUtc), signal);
        Assert.Equal(resumeAtUtc - nowUtc, delay);
    }

    private sealed class InboundSettings : IWhatsAppInboundSettings
    {
        public bool IsEnabled => true;
        public TimeSpan LeaseLifetime => TimeSpan.FromMinutes(2);
        public TimeSpan RetryDelay => TimeSpan.FromSeconds(6);
        public int MaxAttempts => 8;
    }
}
