using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Domain.UnitTests.Forms;

/// <summary>
/// Lo pendiente de una acción para el turno de su organización (ADR 0080, KAN-700): <c>NextAttemptAtUtc</c> dice cuándo la
/// toma el turno y <c>Attempts</c> cuenta las fallas de la etapa en curso.
/// </summary>
public sealed class FormActionExecutionTurnTests
{
    private static readonly DateTime NowUtc = new(2026, 12, 13, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Only_the_first_action_of_a_rule_is_due_when_planned()
    {
        var (first, second) = Plan();

        Assert.Equal(NowUtc, first.NextAttemptAtUtc);
        Assert.Null(second.NextAttemptAtUtc);
        Assert.Equal(0, first.Attempts);
    }

    [Fact]
    public void A_wake_never_delays_a_row_that_is_already_due_sooner_and_resets_its_failures()
    {
        var (action, _) = Plan();
        action.ScheduleRetry(NowUtc.AddMinutes(1));
        Assert.Equal(1, action.Attempts);

        action.Wake(NowUtc.AddMinutes(5));
        Assert.Equal(NowUtc.AddMinutes(1), action.NextAttemptAtUtc);
        Assert.Equal(0, action.Attempts);

        action.Wake(NowUtc);
        Assert.Equal(NowUtc, action.NextAttemptAtUtc);
    }

    [Fact]
    public void A_claimed_row_is_woken_now_when_new_work_arrives()
    {
        var (action, _) = Plan();
        action.Claim(NowUtc.AddMinutes(5));

        action.Wake(NowUtc.AddSeconds(1));

        Assert.Equal(NowUtc.AddSeconds(1), action.NextAttemptAtUtc);
    }

    [Fact]
    public void Retries_count_failures_and_a_postponement_or_settlement_does_not()
    {
        var (action, _) = Plan();
        action.ScheduleRetry(NowUtc.AddSeconds(10));
        action.ScheduleRetry(NowUtc.AddMinutes(1));
        Assert.Equal(2, action.Attempts);

        action.Postpone(NowUtc.AddMinutes(15));
        Assert.Equal(2, action.Attempts);
        Assert.Equal(NowUtc.AddMinutes(15), action.NextAttemptAtUtc);

        action.Settle();
        Assert.Equal(0, action.Attempts);
        Assert.Null(action.NextAttemptAtUtc);
    }

    private static (FormActionExecution First, FormActionExecution Second) Plan()
    {
        FormRule[] rules =
        [
            new(FormRuleEvent.Received, [], [new FormRuleAction(FormRuleActionKind.BuildPdf), new FormRuleAction(FormRuleActionKind.NotifySubmitter)]),
        ];
        var revision = FormRuleSet.Seal(Guid.NewGuid(), 1, rules, Guid.NewGuid(), NowUtc);
        var rule = Assert.Single(revision.ReadRules());
        var recordId = Guid.NewGuid();
        return (FormActionExecution.Create(revision.DefinitionId, recordId, revision.Id, rule, rule.Actions[0], 0, NowUtc, null),
            FormActionExecution.Create(revision.DefinitionId, recordId, revision.Id, rule, rule.Actions[1], 1, NowUtc, null));
    }
}
