using ArquitecturaBaseMultitenant.Domain.WhatsApp;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.WhatsApp;

public sealed class WhatsAppTeamAssistantTests
{
    [Fact]
    public void Each_team_keeps_one_opaque_assistant_and_can_clear_its_assignment()
    {
        var team = WhatsAppTeam.Create("Ventas", WhatsAppInbox.Customers, null, []);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        team.AssignAssistant(first);
        Assert.Equal(first, team.AssistantId);
        team.AssignAssistant(second);
        team.Update("Ventas y pedidos", null, []);
        Assert.Equal(second, team.AssistantId);
        team.AssignAssistant(null);
        Assert.Null(team.AssistantId);
    }
}
