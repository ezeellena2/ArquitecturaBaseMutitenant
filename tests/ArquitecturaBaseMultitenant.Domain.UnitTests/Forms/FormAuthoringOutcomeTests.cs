using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormAuthoringOutcomeTests
{
    [Fact]
    public void Receipt_binds_proposal_turn_requester_and_resource_without_copying_user_content()
    {
        var proposal = Guid.NewGuid();
        var turn = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var created = Guid.NewGuid();
        var now = new DateTime(2026, 12, 12, 10, 0, 0, DateTimeKind.Utc);

        var result = FormAuthoringOutcome.Record(proposal, turn, actor, FormAuthoringKind.Form, created,
            FormCatalogProposalChannel.Home, now);

        Assert.Equal(proposal, result.Id);
        Assert.Equal(turn, result.TurnId);
        Assert.Equal(actor, result.RequestedByUserId);
        Assert.Equal(FormAuthoringKind.Form, result.Kind);
        Assert.Equal(created, result.CreatedId);
        using var provenance = JsonDocument.Parse(result.Provenance);
        Assert.Equal(new[] { "channel", "requestedAtUtc" }, provenance.RootElement.EnumerateObject().Select(property => property.Name));
        Assert.Equal(now, provenance.RootElement.GetProperty("requestedAtUtc").GetDateTime());
    }
}
