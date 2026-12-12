using ArquitecturaBaseMultitenant.Domain.Assistant;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

public sealed class AssistantAgentTests
{
    [Fact]
    public void The_primary_stays_active()
    {
        var primary = AssistantAgent.CreatePrimary();

        var deactivation = primary.Deactivate();

        Assert.Equal(ConversationAgentErrors.PrimaryRequired, deactivation.Error);
        Assert.True(primary.IsActive);
    }

    [Fact]
    public void A_new_assistant_has_a_canonical_name_and_keeps_its_copied_configuration_across_activation()
    {
        var primary = AssistantAgent.CreatePrimary();
        primary.Update("Principal", null, "[{\"active\":true}]", "{\"customers\":{\"formOffersPerDay\":2}}");
        var secondary = AssistantAgent.CopyFrom(primary, "  Cafe\u0301  ", null);

        Assert.False(secondary.IsPrimary);
        Assert.Equal("Cafe\u0301", secondary.Name);
        Assert.Equal("CAFÉ", secondary.NormalizedName);
        Assert.True(secondary.Deactivate().IsSuccess);
        Assert.False(secondary.IsActive);
        secondary.Reactivate();
        Assert.True(secondary.IsActive);
        Assert.Equal(primary.Cases, secondary.Cases);
        Assert.Equal(primary.Limits, secondary.Limits);
    }
}
