using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Recupera solo el contenido sellado por la ejecución, aun si se guardó una revisión posterior.</summary>
internal sealed class FormActionDefinitionResolver(IFormRuleRepository rules)
{
    internal async Task<(FormSealedRule Rule, FormRuleAction Action)> ResolveAsync(FormActionExecution execution, FormRecord record,
        CancellationToken ct)
    {
        if (record.RuleSetId != execution.RuleSetId || execution.DefinitionId != record.DefinitionId)
            throw new InvalidOperationException("The execution does not refer to the record's sealed rules.");

        var revision = await rules.FindByIdAsync(execution.RuleSetId, ct);
        var rule = revision?.ReadRules().SingleOrDefault(candidate => candidate.Id == execution.RuleId && candidate.Event == execution.Event);
        var action = rule?.Actions.SingleOrDefault(candidate => candidate.Id == execution.ActionId);
        if (rule is null || action is null || action.Definition.Kind != execution.Kind)
            throw new InvalidOperationException("The execution refers to a missing sealed action.");

        return (rule, action.Definition);
    }
}
