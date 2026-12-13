using ArquitecturaBaseMultitenant.Application.Common.Quotas;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Time;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Quotas;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.Time;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Configuration;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Forms;

public sealed class FormDocumentQuotaGuardTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_document_reserves_the_sender_and_organization_together_until_civil_midnight(bool admit)
    {
        var organization = Guid.NewGuid();
        var senderId = Guid.NewGuid();
        var day = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        var nextMidnight = day.AddDays(1).AddHours(3);
        var organizationKey = new string('c', 64);
        var senderKey = new string('d', 64);
        var tenant = InterfaceStub.Of<ITenantContext>(new() { ["get_RequiredTenantId"] = _ => organization });
        var timezone = InterfaceStub.Of<ITimeZoneService>(new()
        {
            [nameof(ITimeZoneService.ConvertToLocal)] = _ => day.AddHours(22),
            [nameof(ITimeZoneService.GetDayRangeUtc)] = _ => new DayRangeUtc(day.AddHours(3), nextMidnight),
        });
        var hashes = InterfaceStub.Of<IPrivacyKeyHasher>(new()
        {
            [nameof(IPrivacyKeyHasher.ForWindowQuotaSubject)] = arguments =>
            {
                Assert.Equal(organization, arguments[0]);
                return arguments[1] switch
                {
                    WindowQuotaSubjectKind.Organization when Equals(organization, arguments[2]) => organizationKey,
                    WindowQuotaSubjectKind.Contact when Equals(senderId, arguments[2]) => senderKey,
                    _ => throw new InvalidOperationException("An unexpected subject was hashed."),
                };
            },
        });
        IReadOnlyList<WindowQuotaKey>? released = null;
        var counter = InterfaceStub.Of<IWindowQuotaCounter>(new()
        {
            [nameof(IWindowQuotaCounter.TryReserveAsync)] = arguments =>
            {
                var buckets = Assert.IsAssignableFrom<IReadOnlyList<WindowQuotaBucket>>(arguments[0]);
                Assert.Equal(1, arguments[1]);
                Assert.Collection(buckets, sender => Assert.Equal(3, sender.Limit), org => Assert.Equal(50, org.Limit));
                Assert.All(buckets, bucket => Assert.Equal(nextMidnight, bucket.ExpiresAtUtc));
                return Task.FromResult(new WindowQuotaTally(admit ? [] : [buckets[0].Key], admit ? null : 300));
            },
            [nameof(IWindowQuotaCounter.ReleaseAsync)] = arguments =>
            {
                released = Assert.IsAssignableFrom<IReadOnlyList<WindowQuotaKey>>(arguments[0]);
                Assert.Equal(1, arguments[1]);
                return Task.CompletedTask;
            },
        });
        var clock = new FakeTimeProvider(day.AddDays(1).AddHours(1));
        var guard = new FormDocumentQuotaGuard(tenant, hashes, new WindowQuotaWindowResolver(timezone, clock), counter,
            Options.Create(new FormsOptions { DocumentReadsPerPersonPerDay = 3 }));
        var ct = TestContext.Current.CancellationToken;

        var keys = await guard.TryReserveAsync(StructuredRecipient.Contact(senderId), "America/Argentina/Buenos_Aires", ct);
        if (!admit)
        {
            Assert.Null(keys);
            Assert.Null(released);
            return;
        }
        Assert.NotNull(keys);
        Assert.Equal([
            new WindowQuotaKey(WindowQuotaPurpose.DocumentRead, "civil:2026-12-12", senderKey),
            new WindowQuotaKey(WindowQuotaPurpose.DocumentRead, "civil:2026-12-12", organizationKey),
        ], keys);
        await guard.ReleaseAsync(keys, ct);
        Assert.Equal(keys, released);
    }
}
