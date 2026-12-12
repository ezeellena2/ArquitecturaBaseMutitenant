using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.ValueObjects;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppAgentResolverTests
{
    [Theory]
    [InlineData(false, true, true, WhatsAppInbox.Customers, false)]
    [InlineData(true, false, true, WhatsAppInbox.Customers, false)]
    [InlineData(true, true, false, WhatsAppInbox.Customers, false)]
    [InlineData(true, true, true, WhatsAppInbox.Internal, false)]
    [InlineData(true, true, true, WhatsAppInbox.Customers, true)]
    public async Task Only_an_active_assignment_in_the_conversations_inbox_is_selected(bool routed, bool assigned, bool active,
        WhatsAppInbox teamInbox, bool expected)
    {
        var ct = TestContext.Current.CancellationToken;
        var chat = WhatsAppChat.ForCustomer(Guid.NewGuid(), PhoneNumber.Create("+5491155550123").Value, Guid.NewGuid(),
            new DateTime(2026, 12, 12, 16, 0, 0, DateTimeKind.Utc));
        var teamId = Guid.NewGuid();
        var agentId = Guid.NewGuid();
        if (routed) chat.RouteToTeam(teamId);
        var teamReads = 0;
        var identityReads = 0;
        var teams = InterfaceStub.Of<IWhatsAppTeamReader>(new()
        {
            [nameof(IWhatsAppTeamReader.FindOrganizationAsync)] = values =>
            {
                teamReads++;
                Assert.Equal(teamId, values[0]);
                return Task.FromResult<WhatsAppTeamRow?>(new(teamId, "Equipo", teamInbox, [], null, 1)
                {
                    AssistantId = assigned ? agentId : null,
                });
            },
        });
        var agents = InterfaceStub.Of<IConversationAgentReader>(new()
        {
            [nameof(IConversationAgentReader.ReadIdentitiesAsync)] = values =>
            {
                identityReads++;
                Assert.Equal(agentId, Assert.Single((IReadOnlyCollection<Guid>)values[0]!));
                return Task.FromResult<IReadOnlyList<ConversationAgentIdentity>>([new(agentId, "Asistente", false, active)]);
            },
        });
        var resolver = new WhatsAppAgentResolver(teams, agents);

        Assert.Equal<Guid?>(expected ? agentId : null, await resolver.ChooseAsync(chat, ct));
        Assert.Equal(routed ? 1 : 0, teamReads);
        Assert.Equal(routed && assigned && teamInbox == WhatsAppInbox.Customers ? 1 : 0, identityReads);
    }
}
