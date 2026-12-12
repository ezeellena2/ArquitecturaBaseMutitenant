using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

public sealed class FormRuleSetTests
{
    private static readonly DateTime SavedUtc = new(2026, 12, 12, 14, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void A_sealed_revision_preserves_the_order_and_identity_of_the_rules_and_actions()
    {
        var first = new FormRuleAction(FormRuleActionKind.BuildPdf);
        var second = new FormRuleAction(FormRuleActionKind.NotifySubmitter) { AttachPdf = true };
        FormRule[] rules = [new(FormRuleEvent.Received, [], [first, second])];
        var saved = FormRuleSet.Seal(Guid.NewGuid(), 1, rules, Guid.NewGuid(), SavedUtc);

        var rule = Assert.Single(saved.ReadRules());
        Assert.NotEqual(Guid.Empty, rule.Id);
        Assert.Equal([FormRuleActionKind.BuildPdf, FormRuleActionKind.NotifySubmitter], rule.Actions.Select(action => action.Definition.Kind));
        Assert.NotEqual(rule.Actions[0].Id, rule.Actions[1].Id);
        Assert.Equal(rule.Actions[1].Id, Assert.Single(saved.ReadRules()).Actions[1].Id);
        Assert.True(saved.HasSameRules(rules));
        Assert.False(saved.HasSameRules([rules[0] with { Actions = [second, first] }]));
    }

    [Fact]
    public void Omitted_approval_defaults_match_explicit_defaults_without_changing_the_revision()
    {
        var roleId = Guid.NewGuid();
        var action = new FormRuleAction(FormRuleActionKind.RequestApproval) { RoleId = roleId };
        FormRule[] rules = [new(FormRuleEvent.Received, [], [action])];
        var saved = FormRuleSet.Seal(Guid.NewGuid(), 1, rules, Guid.NewGuid(), SavedUtc);
        var explicitDefaults = action with { SubmitterMayDecide = false, RejectReasonRequired = true };

        Assert.True(saved.HasSameRules([rules[0] with { Actions = [explicitDefaults] }]));
        Assert.DoesNotContain("submitterMayDecide", saved.RulesJson, StringComparison.Ordinal);
        Assert.DoesNotContain("rejectReasonRequired", saved.RulesJson, StringComparison.Ordinal);
        Assert.False(saved.HasSameRules([rules[0] with { Actions = [action with { RejectReasonRequired = false }] }]));
        Assert.Empty(FormRuleSet.Seal(Guid.NewGuid(), 2, [], Guid.NewGuid(), SavedUtc).ReadRules());
    }

    [Fact]
    public void A_rule_from_a_newer_release_keeps_its_unknown_action_kind_readable()
    {
        var future = (FormRuleActionKind)75;
        var saved = FormRuleSet.Seal(Guid.NewGuid(), 1,
            [new(FormRuleEvent.Received, [], [new(future)])], Guid.NewGuid(), SavedUtc);

        var action = Assert.Single(Assert.Single(saved.ReadRules()).Actions);
        Assert.False(Enum.IsDefined(action.Definition.Kind));
        Assert.Equal(future, action.Definition.Kind);
    }
}
