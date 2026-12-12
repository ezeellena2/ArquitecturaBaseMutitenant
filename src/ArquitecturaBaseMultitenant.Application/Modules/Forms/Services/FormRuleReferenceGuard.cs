using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormRuleReferenceGuard(IFormPersonDataRepository data, IFormCatalogRepository catalogs)
{
    internal async Task<IReadOnlyList<FormDraftQuestion>> LockCatalogsAsync(IReadOnlyList<FormRule> rules,
        IReadOnlyList<FormDraftQuestion> questions, CancellationToken ct)
    {
        var referenced = rules.SelectMany(rule => rule.Conditions.Select(condition => condition.FieldId)
            .Concat(rule.Actions.Select(action => action.FieldId).OfType<Guid>())).ToHashSet();
        var selected = questions.Where(question => question.CatalogId is not null && referenced.Contains(question.FieldId)).ToArray();
        await data.LockForDefinitionAsync(null, null, ct);
        await catalogs.LockAsync([.. selected.Select(question => question.CatalogId!.Value).Distinct()], ct);
        return selected;
    }
}
