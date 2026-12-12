using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Una revisión inmutable. La captura sella su identidad y el motor usa los ids de regla y acción de esa revisión.</summary>
public sealed class FormRuleSet : Entity, ITenantOwned
{
    public const int MaxRules = 20;
    public const int MaxSteps = 10;

    // Un consumidor anterior puede leer el código numérico de una acción nueva y dejarla pendiente hasta reconocerla.
    private static readonly JsonSerializerOptions RulesOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private FormRuleSet() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public int Revision { get; private set; }
    public string RulesJson { get; private set; } = "[]";
    public string QuestionsJson { get; private set; } = "[]";
    public Guid CreatedByUserId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static FormRuleSet Seal(Guid definitionId, int revision, IReadOnlyList<FormRule> rules, Guid userId, DateTime savedAtUtc,
        IReadOnlyList<FormDraftQuestion>? questions = null, IReadOnlyList<FormRuleOptionLabel>? selectedOptions = null)
    {
        if (definitionId == Guid.Empty) throw new ArgumentException("A definition id is required.", nameof(definitionId));
        ArgumentOutOfRangeException.ThrowIfLessThan(revision, 1);
        ArgumentNullException.ThrowIfNull(rules);
        if (userId == Guid.Empty) throw new ArgumentException("A creator user id is required.", nameof(userId));
        if (savedAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(savedAtUtc));

        var sealedRules = rules.Select(rule => new FormSealedRule(Guid.CreateVersion7(), rule.Event, rule.Conditions,
            [.. rule.Actions.Select(action => new FormSealedRuleAction(Guid.CreateVersion7(), NormalizeApproval(action)))])
        {
            SelectedOptions = SelectedOptionsFor(rule, selectedOptions),
        }).ToArray();
        return new FormRuleSet
        {
            DefinitionId = definitionId,
            Revision = revision,
            RulesJson = JsonSerializer.Serialize(sealedRules, RulesOptions),
            QuestionsJson = JsonSerializer.Serialize(questions ?? [], FormDraft.JsonOptions),
            CreatedByUserId = userId,
            CreatedAtUtc = savedAtUtc,
        };
    }

    public IReadOnlyList<FormSealedRule> ReadRules() => JsonSerializer.Deserialize<FormSealedRule[]>(RulesJson, RulesOptions) ?? [];

    public bool HasSameRules(IReadOnlyList<FormRule> rules) =>
        string.Equals(JsonSerializer.Serialize(ReadRules().Select(rule => rule.ToDefinition()), RulesOptions),
            JsonSerializer.Serialize(rules.Select(rule => rule with { Actions = [.. rule.Actions.Select(NormalizeApproval)] }), RulesOptions),
            StringComparison.Ordinal);

    private static FormRuleAction NormalizeApproval(FormRuleAction action) => action.Kind == FormRuleActionKind.RequestApproval
        ? action with { SubmitterMayDecide = action.SubmitterMayDecide == true ? true : null, RejectReasonRequired = action.RejectReasonRequired == false ? false : null }
        : action;

    private static FormRuleOptionLabel[]? SelectedOptionsFor(FormRule rule, IReadOnlyList<FormRuleOptionLabel>? options)
    {
        if (options is not { Count: > 0 }) return null;
        var keys = rule.Conditions.SelectMany(condition => condition.Values
            .Select(value => FormConditionOperators.TryParseId(value, out var id) ? (condition.FieldId, id) : default)).ToHashSet();
        FormRuleOptionLabel[] relevant = [.. options.Where(option => keys.Contains((option.FieldId, option.Id)))];
        return relevant.Length > 0 ? relevant : null;
    }
}

public sealed record FormSealedRule(Guid Id, FormRuleEvent Event, IReadOnlyList<FormRuleCondition> Conditions,
    IReadOnlyList<FormSealedRuleAction> Actions)
{
    public IReadOnlyList<FormRuleOptionLabel>? SelectedOptions { get; init; }

    public FormRule ToDefinition() => new(Event, Conditions, [.. Actions.Select(action => action.Definition)]);

    public override string ToString() => nameof(FormSealedRule);
}

public sealed record FormRuleOptionLabel(Guid FieldId, Guid Id, string Label)
{
    public override string ToString() => nameof(FormRuleOptionLabel);
}

public sealed record FormSealedRuleAction(Guid Id, FormRuleAction Definition)
{
    public override string ToString() => nameof(FormSealedRuleAction);
}
