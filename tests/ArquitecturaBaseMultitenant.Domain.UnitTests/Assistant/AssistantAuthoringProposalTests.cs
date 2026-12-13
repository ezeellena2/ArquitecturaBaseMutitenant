using ArquitecturaBaseMultitenant.Domain.Assistant;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Assistant;

public sealed class AssistantAuthoringProposalTests
{
    [Fact]
    public void Authoring_holds_a_private_draft_without_action_metadata_or_attempts()
    {
        var now = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        var proposal = AssistantProposal.CreateAuthoring(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            AssistantProposal.FormKind, """{"content":{"name":"Stock"}}""", now);

        Assert.Equal(AssistantProposal.FormKind, proposal.Kind);
        Assert.Equal(AssistantProposalStatus.New, proposal.State);
        Assert.Equal("""{"content":{"name":"Stock"}}""", proposal.Content);
        Assert.Null(proposal.ActionId);
        Assert.Null(proposal.ActionVersion);
        Assert.Throws<InvalidOperationException>(() => proposal.AddAttemptKey(Guid.NewGuid(), now));
    }

    [Theory]
    [InlineData(AssistantProposal.CatalogKind)]
    [InlineData(AssistantProposal.CatalogImportKind)]
    public void Catalog_variants_share_replacement_and_leave_actions_and_forms_alone(string kind) =>
        Assert.Equal(new[] { AssistantProposal.CatalogKind, AssistantProposal.CatalogImportKind }, AssistantProposal.ReplacementKinds(kind));

    [Theory]
    [InlineData(AssistantProposal.FormKind)]
    [InlineData(AssistantProposal.ActionKind)]
    public void Form_and_action_replacement_are_independent(string kind) =>
        Assert.Equal(new[] { kind }, AssistantProposal.ReplacementKinds(kind));

    [Fact]
    public void Authoring_requires_an_object_payload()
    {
        var now = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        Assert.Throws<ArgumentException>(() => AssistantProposal.CreateAuthoring(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), AssistantProposal.FormKind, "[]", now));
    }
}
