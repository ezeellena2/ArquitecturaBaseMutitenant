using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAssistantMenuGuardTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 12, 15, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, false, false, false, 1, 0, false)]
    [InlineData(true, false, true, true, 1, 0, false)]
    [InlineData(false, false, true, false, 0, 0, false)]
    [InlineData(false, true, true, false, 1, 1, false)]
    [InlineData(false, true, true, true, 1, 1, true)]
    [InlineData(false, true, false, false, 1, 0, false)]
    public async Task Routing_waits_only_for_an_available_menu_and_multiple_active_assistants(bool startsWithBot, bool pending,
        bool multiple, bool allowsMenu, int expectedCounts, int expectedMenuReads, bool available)
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = Open(WhatsAppInbox.Customers);
        var menuId = Guid.NewGuid();
        if (pending) chat.AwaitAssistantTeamMenu(menuId);
        var counts = 0;
        var menuReads = 0;
        var agents = InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.HasMultipleActiveAsync)] = _ =>
            {
                counts++;
                return Task.FromResult(multiple);
            },
        });
        var chats = InterfaceStub.Of<IWhatsAppChatRepository>(new()
        {
            [nameof(IWhatsAppChatRepository.HasAvailableAssistantMenuAsync)] = values =>
            {
                menuReads++;
                Assert.Equal(menuId, values[0]);
                Assert.Equal(NowUtc, values[1]);
                return Task.FromResult(available);
            },
        });
        var guard = new WhatsAppAssistantMenuGuard(agents, chats, new FakeTimeProvider(NowUtc));

        Assert.Equal(allowsMenu, await guard.CanRouteAsync(chat, startsWithBot, NowUtc, ct));
        Assert.Equal<Guid?>(pending && available ? menuId : null, chat.AssistantTeamMenuOutboxId);
        Assert.Equal(expectedCounts, counts);
        Assert.Equal(expectedMenuReads, menuReads);
    }

    [Fact]
    public async Task Internal_chats_and_arrivals_before_the_latest_message_never_open_an_assistant_menu()
    {
        var ct = TestContext.Current.CancellationToken;
        var guard = new WhatsAppAssistantMenuGuard(InterfaceStub.Of<IConversationAgentReader>([]),
            InterfaceStub.Of<IWhatsAppChatRepository>([]), new FakeTimeProvider(NowUtc));

        Assert.False(await guard.CanRouteAsync(Open(WhatsAppInbox.Internal), true, NowUtc, ct));
        Assert.False(await guard.CanRouteAsync(Open(WhatsAppInbox.Customers), true, NowUtc.AddSeconds(-1), ct));
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public async Task An_option_chosen_after_the_menu_ended_routes_only_while_the_chat_has_no_team(bool hasTeam, bool multiple,
        bool expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = Open(WhatsAppInbox.Customers);
        if (hasTeam) chat.RouteToTeam(Guid.NewGuid());
        var agents = InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.HasMultipleActiveAsync)] = _ => Task.FromResult(multiple),
        });
        var guard = new WhatsAppAssistantMenuGuard(agents, InterfaceStub.Of<IWhatsAppChatRepository>([]), new FakeTimeProvider(NowUtc));

        Assert.False(await guard.CanRouteAsync(chat, false, NowUtc, ct));
        Assert.Equal(expected, await guard.CanRouteAsync(chat, false, NowUtc, ct, choosesOption: true));
        Assert.Null(chat.AssistantTeamMenuOutboxId);
    }

    [Fact]
    public async Task An_option_of_the_pending_menu_routes_even_after_the_other_assistants_were_retired()
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = Open(WhatsAppInbox.Customers);
        chat.AwaitAssistantTeamMenu(Guid.NewGuid());
        var agents = InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.HasMultipleActiveAsync)] = _ => Task.FromResult(false),
        });
        var guard = new WhatsAppAssistantMenuGuard(agents, InterfaceStub.Of<IWhatsAppChatRepository>([]), new FakeTimeProvider(NowUtc));

        Assert.True(await guard.CanRouteAsync(chat, false, NowUtc, ct, choosesOption: true));
        Assert.NotNull(chat.AssistantTeamMenuOutboxId);
    }

    private static WhatsAppChat Open(WhatsAppInbox inbox)
    {
        var phone = PhoneNumber.Create("+5491155550123").Value;
        var chat = inbox == WhatsAppInbox.Customers
            ? WhatsAppChat.ForCustomer(Guid.NewGuid(), phone, Guid.NewGuid(), NowUtc)
            : WhatsAppChat.ForMember(Guid.NewGuid(), phone, Guid.NewGuid(), NowUtc);
        chat.SetInitialAttention(WhatsAppAttentionMode.Assistant);
        chat.RecordInbound(NowUtc, "Hola");
        return chat;
    }
}
