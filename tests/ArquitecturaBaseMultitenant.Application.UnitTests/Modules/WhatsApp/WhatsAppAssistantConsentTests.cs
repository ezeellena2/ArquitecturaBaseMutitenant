using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantConsentTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("+5491155550123").Value;
    private readonly Guid _user = Guid.NewGuid();
    private readonly Guid _period = Guid.NewGuid();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Unlinking_and_linking_again_do_not_restore_an_old_permission(bool byCode)
    {
        var link = NewLink(Guid.NewGuid());
        if (byCode) link.RequestLinkCode(Guid.NewGuid());
        link.Link("Ana", NowUtc);
        Assert.Null(link.AssistantAllowedAtUtc);
        link.AllowAssistant(NowUtc);
        link.AllowAssistant(NowUtc.AddMinutes(1));
        Assert.Equal(NowUtc, link.AssistantAllowedAtUtc);
        link.Unlink();
        link.Link("Ana", NowUtc.AddMinutes(2));
        Assert.Null(link.AssistantAllowedAtUtc);
    }

    [Fact]
    public void The_invited_person_keeps_their_grant_once_without_linking_messages_by_default()
    {
        var phone = LoginMethod.CreatePhone(_user, Phone);
        phone.Verify(NowUtc);
        var grant = WhatsAppMemberAssistantAccess.Allow(_user, _period, phone, "1", NowUtc);
        Assert.Equal("0123", grant.Ending);
        var chat = WhatsAppChat.ForMember(Guid.NewGuid(), Phone, _user, NowUtc);
        var link = NewLink(chat.Id);
        Assert.False(grant.MoveTo(link, chat, Guid.NewGuid(), phone.Id));
        Assert.False(grant.MoveTo(link, chat, _period, Guid.NewGuid()));
        Assert.False(grant.MoveTo(NewLink(Guid.NewGuid()), chat, _period, phone.Id));
        Assert.False(grant.MoveTo(NewLink(chat.Id, Guid.NewGuid()), chat, _period, phone.Id));
        var customer = WhatsAppChat.ForCustomer(Guid.NewGuid(), Phone, Guid.NewGuid(), NowUtc);
        Assert.False(grant.MoveTo(NewLink(customer.Id), customer, _period, phone.Id));
        Assert.Null(link.AssistantAllowedAtUtc);
        Assert.True(grant.MoveTo(link, chat, _period, phone.Id));
        Assert.False(grant.MoveTo(link, chat, _period, phone.Id));
        Assert.Equal(WhatsAppConversationLinkState.Unlinked, link.State);
        link.RequestLinkCode(Guid.NewGuid());
        link.Link("Ana", NowUtc.AddMinutes(1));
        Assert.Equal(NowUtc, link.AssistantAllowedAtUtc);
        link.RevokeAssistant();
        Assert.Null(link.AssistantAllowedAtUtc);
    }

    [Fact]
    public void An_unverified_method_or_somebody_elses_phone_cannot_authorize_a_chat()
    {
        var phone = LoginMethod.CreatePhone(_user, Phone);
        Assert.Throws<ArgumentException>(() => WhatsAppMemberAssistantAccess.Allow(_user, _period, phone, "1", NowUtc));
        phone.Verify(NowUtc);
        Assert.Throws<ArgumentException>(() => WhatsAppMemberAssistantAccess.Allow(Guid.NewGuid(), _period, phone, "1", NowUtc));
        Assert.Throws<ArgumentException>(() => WhatsAppMemberAssistantAccess.Allow(_user, Guid.Empty, phone, "1", NowUtc));
    }

    private WhatsAppConversationLink NewLink(Guid chatId, Guid? account = null) =>
        WhatsAppConversationLink.CreateUnlinked(Guid.NewGuid(), chatId, account ?? _user, "Organización", "+5491155550456", NowUtc);
}
