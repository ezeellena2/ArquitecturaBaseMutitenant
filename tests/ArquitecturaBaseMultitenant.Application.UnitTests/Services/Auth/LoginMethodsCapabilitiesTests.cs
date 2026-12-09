using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Messaging;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Phones;
using ArquitecturaBaseMultitenant.Application.Services.Auth;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using Microsoft.Extensions.Logging.Abstractions;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Auth;

public sealed class LoginMethodsCapabilitiesTests
{
    [Fact]
    public void Audit_method_comes_from_the_registered_channel_even_if_it_becomes_unavailable()
    {
        var channels = new ILoginCodeChannel[]
        {
            new Channel("email", LoginMethodType.Email, true, [], null),
            new Channel("phone-test", LoginMethodType.Phone, false, [], null, LoginAuditMethod.WhatsAppCode),
            new Channel("other-phone", LoginMethodType.Phone, true, [], null),
        };
        var resolver = new LoginDestinationResolver(new UnusedPhoneParser(), channels);
        var phone = PhoneNumber.Create("+5491123456789").Value;
        Assert.Equal(LoginAuditMethod.WhatsAppCode, resolver.AuditMethod(LoginCodeDestination.ForPhone(phone, "phone-test")));
        Assert.Equal(LoginAuditMethod.Code, resolver.AuditMethod(LoginCodeDestination.ForPhone(phone, "other-phone")));
        Assert.Equal(LoginAuditMethod.Code, resolver.AuditMethod(LoginCodeDestination.ForEmail(Email.Create("audit@example.test").Value)));
    }

    [Fact]
    public async Task Destination_resolver_requires_exactly_one_contact_via_field_errors()
    {
        var ct = TestContext.Current.CancellationToken;
        var resolver = new LoginDestinationResolver(new UnusedPhoneParser(), []);
        var missing = Assert.IsType<ValidationError>((await resolver.ResolveAsync(null, null, null, ct)).Error);
        var both = Assert.IsType<ValidationError>((await resolver.ResolveAsync("audit@example.test",
            new ArquitecturaBaseMultitenant.Application.Models.Common.PhoneInputRequest("AR", "1123456789"), "email", ct)).Error);

        Assert.Equal(["email", "phone"], missing.Errors.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(["email", "phone"], both.Errors.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Capabilities_come_from_available_registered_channels_without_a_specific_phone_key()
    {
        var service = new LoginMethodsService([
            new Channel("email", LoginMethodType.Email, true, [], null),
            new Channel("phone-test", LoginMethodType.Phone, true, ["AR"], "+5491123456789"),
            new Channel("unavailable", LoginMethodType.Phone, false, ["UY"], "+59899123456"),
        ], new Google(), TimeProvider.System, NullLogger<LoginMethodsService>.Instance);
        var result = await service.GetLoginMethodsAsync(TestContext.Current.CancellationToken);
        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value.Channels.Count);
        var phone = Assert.Single(result.Value.Channels, value => value.Key == "phone-test");
        Assert.Equal(["AR"], phone.Countries);
        Assert.Equal("+5491123456789", phone.ContactPhone);
        Assert.Null(Assert.Single(result.Value.Channels, value => value.Key == "email").ContactPhone);
    }

    private sealed class Google : IGoogleAvailability { public bool IsEnabled => false; }
    private sealed class UnusedPhoneParser : IPhoneNumberParser
    {
        public Result<PhoneNumber> Parse(string? country, string? number, PhoneUsage usage) => throw new NotSupportedException();
    }
    private sealed record Channel(string Key, LoginMethodType SupportedMethodType, bool IsAvailable,
        IReadOnlyList<string> Countries, string? ContactPhone, LoginAuditMethod AuditMethod = LoginAuditMethod.Code) : ILoginCodeChannel
    {
        public Task<IReadOnlyList<string>> CountriesAsync(CancellationToken ct) => Task.FromResult(Countries);
        public Task<Result> ValidateNewDestinationAsync(LoginCodeDestination destination, string? country, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<string> RenderLoginCodeAsync(string destination, string code, int lifetimeMinutes, CultureProfile culture, CancellationToken ct) => throw new NotSupportedException();
        public void EnqueueRenderedLoginCode(string payload, int lifetimeMinutes, Guid? userId = null) => throw new NotSupportedException();
        public Task EnqueueSignupAsync(string destination, string code, int lifetimeMinutes, CultureProfile culture, CancellationToken ct) => throw new NotSupportedException();
        public Task EnqueueVerificationAsync(Guid? userId, string destination, string code, int lifetimeMinutes, CultureProfile culture, CancellationToken ct) => throw new NotSupportedException();
    }
}
