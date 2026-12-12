using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Una revisión inmutable. La captura sella su identidad y el motor usa los ids de regla y acción de esa revisión.</summary>
public sealed class FormRuleSet : Entity, ITenantOwned
{
    private FormRuleSet() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public int Revision { get; private set; }
    public string RulesJson { get; private set; } = "[]";
    public string QuestionsJson { get; private set; } = "[]";
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormRuleSet Seal(Guid definitionId, int revision, IReadOnlyList<FormRule> rules, Guid userId, DateTime savedAtUtc,
        string questionsJson = "[]")
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        ArgumentNullException.ThrowIfNull(rules);
        if (userId == Guid.Empty) throw new ArgumentException("A creator user id is required.", nameof(userId));
        if (savedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(savedAtUtc));

        var sealedRules = rules.Select(rule => new FormSealedRule(Guid.CreateVersion7(), rule.Event, rule.Conditions,
            [.. rule.Actions.Select(action => new FormSealedRuleAction(Guid.CreateVersion7(), NormalizeApproval(action)))])).ToArray();
        return new FormRuleSet
        {
            DefinitionId = definitionId,
            Revision = revision,
            RulesJson = JsonSerializer.Serialize(sealedRules, FormDraft.JsonOptions),
            QuestionsJson = questionsJson,
            CreatedByUserId = userId,
            CreatedAtUtc = savedAtUtc,
        };
    }

    public IReadOnlyList<FormSealedRule> ReadRules() => JsonSerializer.Deserialize<FormSealedRule[]>(RulesJson, FormDraft.JsonOptions) ?? [];

    public bool HasSameRules(IReadOnlyList<FormRule> rules) =>
        string.Equals(JsonSerializer.Serialize(ReadRules().Select(rule => rule.ToDefinition()), FormDraft.JsonOptions),
            JsonSerializer.Serialize(rules.Select(rule => rule with { Actions = [.. rule.Actions.Select(NormalizeApproval)] }), FormDraft.JsonOptions),
            StringComparison.Ordinal);

    private static FormRuleAction NormalizeApproval(FormRuleAction action) => action.Kind == FormRuleActionKind.RequestApproval
        ? action with { SubmitterMayDecide = action.SubmitterMayDecide == true ? true : null, RejectReasonRequired = action.RejectReasonRequired == false ? false : null }
        : action;
}

public sealed record FormSealedRule(Guid Id, FormRuleEvent Event, IReadOnlyList<FormRuleCondition> Conditions,
    IReadOnlyList<FormSealedRuleAction> Actions)
{
    public FormRule ToDefinition() => new(Event, Conditions, [.. Actions.Select(action => action.Definition)]);

    public override string ToString() => nameof(FormSealedRule);
}

public sealed record FormSealedRuleAction(Guid Id, FormRuleAction Definition)
{
    public override string ToString() => nameof(FormSealedRuleAction);
}
