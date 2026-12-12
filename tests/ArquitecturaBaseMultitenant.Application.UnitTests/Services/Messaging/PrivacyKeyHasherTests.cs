using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Domain.Messaging;
using ArquitecturaBaseMultitenant.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Messaging;

public sealed class PrivacyKeyHasherTests
{
    private readonly PrivacyKeyHasher _hasher = new(Options.Create(new LoginCodeHashOptions
    {
        HashKey = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=",
    }));

    [Theory]
    [InlineData("192.0.2.5", "752d8fcd9ae7969f39686ab3b913c5f6")]
    [InlineData("::ffff:192.0.2.5", "752d8fcd9ae7969f39686ab3b913c5f6")]
    [InlineData("2001:db8:abcd:1234::5", "7e8f36b65c2d5e13dab982c9f4303e3a")]
    [InlineData("2001:db8:abcd:1234:ffff::8", "7e8f36b65c2d5e13dab982c9f4303e3a")]
    public void Keeps_the_prefix_and_encoding_of_existing_http_counters(string ipAddress, string expected) =>
        Assert.Equal(expected, _hasher.ForRequestAddress(ipAddress));

    [Fact]
    public void Keeps_the_full_message_key_and_domains_by_scope()
    {
        var subject = Guid.Parse("10000000-0000-4000-8000-000000000001");
        Assert.Equal("2a9484aa52340a6448839f26b77631357de627a3c055e003770ec168c7f22ae4", _hasher.ForAddress("192.0.2.5"));
        Assert.Equal("e3e7b23063172079bdf102750527b204246b162b038343108d6f836c10559e04",
            _hasher.ForSubject(MessageQuotaScope.Inviter, subject));
        Assert.NotEqual(_hasher.ForSubject(MessageQuotaScope.Inviter, subject), _hasher.ForSubject(MessageQuotaScope.Organization, subject));
        Assert.Throws<ArgumentException>(() => _hasher.ForSubject(MessageQuotaScope.Inviter, Guid.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => _hasher.ForSubject(MessageQuotaScope.Global, subject));
    }

    [Fact]
    public void Keeps_the_numeric_day_component_and_base64_of_whatsapp_code_counters()
    {
        var day = new DateOnly(2026, 12, 12);
        Assert.Equal("bcTQJ9wvSPoHdug/qQ4l79O7EZcE52z3Bqvivc+zMPo=", _hasher.ForWhatsAppCodeAddress("192.0.2.5", "demo", day));
        Assert.NotEqual(_hasher.ForWhatsAppCodeAddress("192.0.2.5", "demo", day), _hasher.ForWhatsAppCodeAddress("192.0.2.5", "demo", day.AddDays(1)));
        Assert.Equal(_hasher.ForWhatsAppCodeAddress(null, "demo", day), _hasher.ForWhatsAppCodeAddress("unknown", "demo", day));
    }

    [Fact]
    public void A_durable_window_subject_is_scoped_by_organization_and_subject_kind()
    {
        var organization = Guid.Parse("20000000-0000-4000-8000-000000000002");
        var subject = Guid.Parse("10000000-0000-4000-8000-000000000001");
        var contact = _hasher.ForWindowQuotaSubject(organization, WindowQuotaSubjectKind.Contact, subject);
        Assert.Equal("d1a320fac8960f79526fc97d8230afa91ef614f833d3b36ffdebad8a26f7196b", contact);
        Assert.NotEqual(contact, _hasher.ForWindowQuotaSubject(organization, WindowQuotaSubjectKind.Account, subject));
        Assert.NotEqual(contact, _hasher.ForWindowQuotaSubject(subject, WindowQuotaSubjectKind.Contact, subject));
        Assert.NotEqual(contact, _hasher.ForSubject(MessageQuotaScope.Inviter, subject));
        Assert.Throws<ArgumentException>(() => _hasher.ForWindowQuotaSubject(Guid.Empty, WindowQuotaSubjectKind.Contact, subject));
        Assert.Throws<ArgumentException>(() => _hasher.ForWindowQuotaSubject(organization, WindowQuotaSubjectKind.Organization, subject));
    }
}
