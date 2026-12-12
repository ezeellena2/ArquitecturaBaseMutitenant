using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Models.Time;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantCounterGuardTests
{
    [Fact]
    public async Task A_full_offer_bucket_rolls_back_the_reply_reserved_in_the_same_plan()
    {
        var ct = TestContext.Current.CancellationToken;
        var organization = Guid.NewGuid();
        var chat = Guid.NewGuid();
        var start = new DateTime(2026, 12, 12, 3, 0, 0, DateTimeKind.Utc);
        var clock = new FakeTimeProvider(start.AddHours(8));
        var zones = InterfaceStub.Of<ITimeZoneService>(new()
        {
            [nameof(ITimeZoneService.ConvertToLocal)] = _ => start.AddHours(5),
            [nameof(ITimeZoneService.GetDayRangeUtc)] = _ => new DayRangeUtc(start, start.AddDays(1)),
        });
        var tenant = InterfaceStub.Of<ITenantContext>(new() { ["get_RequiredTenantId"] = _ => organization });
        var hasher = InterfaceStub.Of<IPrivacyKeyHasher>(new()
        {
            [nameof(IPrivacyKeyHasher.ForWindowQuotaSubject)] = values =>
            {
                Assert.Equal(organization, values[0]);
                Assert.Equal(WindowQuotaSubjectKind.Chat, values[1]);
                Assert.Equal(chat, values[2]);
                return new string('a', 64);
            },
        });
        var attempted = new List<WindowQuotaBucket>();
        WindowQuotaKey? returned = null;
        var counter = InterfaceStub.Of<IWindowQuotaCounter>(new()
        {
            [nameof(IWindowQuotaCounter.TryReserveAsync)] = inputs =>
            {
                var bucket = Assert.Single((IReadOnlyList<WindowQuotaBucket>)inputs[0]!);
                attempted.Add(bucket);
                Assert.Equal(1, inputs[1]);
                return Task.FromResult(bucket.Key.Purpose == WindowQuotaPurpose.AssistantReply
                    ? new WindowQuotaTally([], null) : new WindowQuotaTally([bucket.Key], 60));
            },
            [nameof(IWindowQuotaCounter.ReleaseAsync)] = inputs =>
            {
                returned = Assert.Single((IReadOnlyList<WindowQuotaKey>)inputs[0]!);
                Assert.Equal(1, inputs[1]);
                return Task.CompletedTask;
            },
        });
        var guard = new WhatsAppAssistantCounterGuard(tenant, hasher, new WindowQuotaWindowResolver(zones, clock), counter);
        var proposed = new ConversationProposedAction(null, ConversationActionKind.ExactReply, null, "Hola", null, [], []);
        var result = await guard.TryReserveAsync(chat, "America/Argentina/Buenos_Aires", [
            new(proposed, WhatsAppConversationCharge.Offer), new(proposed, WhatsAppConversationCharge.Reply),
        ], new ConversationAgentInboxLimits(200, 20, 2, null), ct);

        Assert.Equal(WhatsAppNeedsPersonReason.DailyOfferLimit, result.LimitReached);
        Assert.Equal(2, result.RejectedLimit);
        Assert.Empty(result.Reservations);
        Assert.Equal([WindowQuotaPurpose.AssistantReply, WindowQuotaPurpose.AssistantFormOffer], attempted.Select(bucket => bucket.Key.Purpose));
        Assert.All(attempted, bucket => Assert.Equal(start.AddDays(1), bucket.ExpiresAtUtc));
        Assert.Equal(attempted[0].Key, returned);
    }
}
