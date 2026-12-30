using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Identity;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Notifications;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Identity;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantLinkTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 30, 10, 0, 0, DateTimeKind.Utc);
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _period = Guid.NewGuid();
    private readonly PhoneNumber _phone = PhoneNumber.Create("+5491155554321").Value;
    private readonly WhatsAppChannel _channel = WhatsAppChannel.Connect(Guid.NewGuid(), null, "number", "business",
        PhoneNumber.Create("+5491155550123").Value, "Organización", false, true, WhatsAppChannelSource.Signup, "UTC", NowUtc);
    private readonly LoginMethod _method;
    private WhatsAppConversationLink? _link;
    private int _moves;

    public WhatsAppAssistantLinkTests()
    {
        _method = LoginMethod.CreatePhone(_user, _phone);
        _method.Verify(NowUtc);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task An_inbound_message_transfers_only_the_consent_of_the_verified_employee_once(bool employee, bool signInAvailable)
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = employee ? WhatsAppChat.ForMember(_channel.Id, _phone, _user, NowUtc)
            : WhatsAppChat.ForCustomer(_channel.Id, _phone, Guid.NewGuid(), NowUtc);
        var writer = Writer();
        var context = signInAvailable ? Inbound() : Inbound() with { OriginalMethod = null, OriginalMethodAvailable = false };
        await writer.RecordInboundAsync(chat, context, NowUtc, false, ct);
        var link = Assert.IsType<WhatsAppConversationLink>(_link);
        Assert.Equal(WhatsAppConversationLinkState.Unlinked, link.State);
        Assert.Equal(employee ? NowUtc : (DateTime?)null, link.AssistantAllowedAtUtc);
        Assert.Equal(!employee, await writer.LinkAsync(chat, context, NowUtc, ct));
        Assert.Equal(employee ? NowUtc : (DateTime?)null, link.AssistantAllowedAtUtc);
        link.Unlink();
        await writer.RecordInboundAsync(chat, context, NowUtc.AddMinutes(1), false, ct);
        Assert.Null(link.AssistantAllowedAtUtc);
        Assert.Equal(employee ? 1 : 0, _moves);
    }

    [Fact]
    public async Task A_recycled_number_cannot_move_an_old_grant()
    {
        var chat = WhatsAppChat.ForMember(_channel.Id, _phone, _user, NowUtc);
        await Writer().RecordInboundAsync(chat, Inbound() with { OriginalMethodOwned = false }, NowUtc, false,
            TestContext.Current.CancellationToken);
        Assert.Null(_link);
        Assert.Equal(0, _moves);
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("method")]
    [InlineData("account")]
    [InlineData("unverified")]
    [InlineData("later")]
    public async Task An_unavailable_login_does_not_relax_the_verified_original_identity(string change)
    {
        var phone = change == "phone" ? PhoneNumber.Create("+5491155554322").Value : _phone;
        var chat = WhatsAppChat.ForMember(_channel.Id, phone, _user, NowUtc);
        var context = Inbound() with { OriginalMethod = null, OriginalMethodAvailable = false };
        if (change == "method") context.Contact!.Link(Guid.NewGuid(), _user);
        if (change == "account") context.Contact!.Link(_method.Id, Guid.NewGuid());
        if (change == "unverified") context = context with { OriginalMethodVerifiedAtUtc = null };
        if (change == "later") context = context with { OriginalMethodVerifiedAtUtc = NowUtc.AddSeconds(1) };

        await Writer().RecordInboundAsync(chat, context, NowUtc, false, TestContext.Current.CancellationToken);

        Assert.Equal(0, _moves);
        Assert.Null(_link?.AssistantAllowedAtUtc);
    }

    private WhatsAppInboundContext Inbound()
    {
        var contact = WhatsAppContact.Create(_phone, NowUtc);
        contact.Link(_method.Id, _user);
        var message = WhatsAppMessage.Create("number", "message", "inbound", WhatsAppMessageDirection.Inbound,
            WhatsAppMessageKind.Text, WhatsAppMessageStatus.Pending, NowUtc, NowUtc, contact.Id,
            originalUserId: _user, originalMethodId: _method.Id);
        var account = new UserAccountRow(_user, "Ana", "es-AR", "UTC", UserStatus.Active, false, null, null);
        return new(message, contact, account, _method, true, OriginalMethodOwned: true, OriginalMethodVerifiedAtUtc: NowUtc);
    }

    private WhatsAppConversationLinkWriter Writer()
    {
        var links = InterfaceStub.Of<IWhatsAppConversationLinkRepository>(new()
        {
            ["GetByChatAsync"] = _ => Task.FromResult(_link),
            ["Add"] = args => { _link = (WhatsAppConversationLink)args[0]!; return null; },
            ["MoveAssistantAccessAsync"] = args =>
            {
                _moves++;
                var grant = WhatsAppMemberAssistantAccess.Allow(_user, _period, _method, "1", NowUtc);
                Assert.True(grant.MoveTo((WhatsAppConversationLink)args[0]!, (WhatsAppChat)args[1]!, _period, (Guid)args[2]!));
                return Task.CompletedTask;
            },
        });
        var personal = new UserTenantAccessRow(Guid.NewGuid(), TenantKind.Personal, "Personal", null,
            TenantStatus.Active, MemberStatus.Active, NowUtc);
        var settings = new TenantSettingsRow(_channel.OrganizationId!.Value, "es-AR", "UTC", "ARS", "Organización");
        return new(links,
            InterfaceStub.Of<IUserTenantAccessReader>(new() { ["ListForUserAsync"] = _ => Task.FromResult<IReadOnlyList<UserTenantAccessRow>>([personal]) }),
            InterfaceStub.Of<ITenantSettingsReader>(new() { ["FindCurrentAsync"] = _ => Task.FromResult<TenantSettingsRow?>(settings) }),
            InterfaceStub.Of<IWhatsAppChannelRepository>(new() { ["GetAsync"] = _ => Task.FromResult<WhatsAppChannel?>(_channel) }),
            InterfaceStub.Of<IUserLookup>([]), new WhatsAppLiveNoticeIssuer(
                InterfaceStub.Of<ILiveNoticeOutbox>(new() { ["Add"] = _ => null }), new FakeTenantContext(), null!));
    }
}
