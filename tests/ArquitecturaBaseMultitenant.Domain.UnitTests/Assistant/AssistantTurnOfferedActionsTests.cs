using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

/// <summary>ADR 0068 §6: el turno sella sus acciones una vez, y un turno con acciones va en la versión 2 del motor (0064 §6).</summary>
public sealed class AssistantTurnOfferedActionsTests
{
    private static readonly DateTime Now = new(2026, 11, 26, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(true, false, 2)]
    [InlineData(false, false, 1)]
    [InlineData(true, true, 7)]
    [InlineData(false, true, 7)]
    public void The_engine_must_understand_the_offered_actions_and_company_selection(bool offersActions, bool choice, int version)
    {
        var work = AssistantTurnWork.Create(Guid.CreateVersion7(), Guid.CreateVersion7(), Access.Business, Guid.CreateVersion7(),
            TenantKind.Business, "es-AR", "America/Argentina/Buenos_Aires", null, Guid.CreateVersion7(), "fake-chat-model",
            "Low", AssistantKeyFunding.PlatformKey, Now, Now.AddMinutes(5), offersActions, hasCompanyChoice: choice);

        Assert.Equal(version, work.EngineVersion);
        Assert.Equal(2, AssistantTurnWork.WithActionsEngineVersion);
        Assert.Equal(3, AssistantTurnWork.ChannelEngineVersion);
        Assert.Equal(4, AssistantTurnWork.HomeMediaEngineVersion);
        Assert.Equal(6, AssistantTurnWork.ContextEngineVersion);
        Assert.Equal(8, AssistantTurnWork.PersonChannelEngineVersion);
        Assert.Equal(AssistantTurnWork.PersonChannelEngineVersion, AssistantTurnWork.CurrentEngineVersion);
    }

    [Fact]
    public void A_channel_turn_has_its_own_binding_and_no_person()
    {
        var organizationId = Guid.CreateVersion7();
        var channel = new AssistantFinancialBinding(null, Access.Business, organizationId, Guid.CreateVersion7(), Guid.CreateVersion7());
        var work = AssistantTurnWork.CreateChannel(Guid.CreateVersion7(), channel, "es-AR", "America/Argentina/Buenos_Aires",
            Guid.CreateVersion7(), "fake-chat-model", "Low", AssistantKeyFunding.PlatformKey, Now, Now.AddMinutes(5));

        Assert.Null(work.OwnerUserId);
        Assert.Equal(organizationId, work.ScopeTenantId);
        Assert.Equal(channel.ChannelId, work.ChannelId);
        Assert.Equal(channel.ChannelConversationId, work.ChannelConversationId);
        Assert.Equal(3, work.EngineVersion);
        Assert.Throws<ArgumentException>(() => (channel with { ChannelConversationId = null }).Validate());
    }

    [Fact]
    public void The_offered_actions_are_sealed_once()
    {
        var turn = AssistantTurn.Create(Guid.CreateVersion7(), Now);

        turn.OfferActions(["users.invite@1", "roles.create@1", "users.invite@1"]);

        Assert.Equal(new[] { "users.invite@1", "roles.create@1" }, turn.ReadOfferedActions());
        Assert.Throws<InvalidOperationException>(() => turn.OfferActions(["roles.edit@1"]));
    }

    [Fact]
    public void A_turn_without_actions_seals_nothing()
    {
        var turn = AssistantTurn.Create(Guid.CreateVersion7(), Now);

        turn.OfferActions([]);

        Assert.Null(turn.OfferedActions);
        Assert.Empty(turn.ReadOfferedActions());
    }
}
