using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormTemplateChangeBuilder
{
    public static IReadOnlyList<FormTemplateChange> Build(FormTemplateDraft latest, FormTemplateDraft? previous)
    {
        var changes = new List<FormTemplateChange>();
        Add(changes, FormTemplateChangeTarget.Question, latest.Questions, previous?.Questions ?? [],
            question => question.FieldId.ToString("D"), question => question.Label ?? "");
        Add(changes, FormTemplateChangeTarget.Catalog, latest.Catalogs, previous?.Catalogs ?? [],
            catalog => catalog.CatalogRef.ToString("D"), catalog => catalog.Name ?? "");
        var title = FormsTexts.Get("Forms.Template.ChangeRule");
        var nextRules = IndexRules(latest.Rules);
        var previousRules = IndexRules(previous?.Rules ?? []);
        Add(changes, FormTemplateChangeTarget.Rule, nextRules, previousRules,
            rule => FormCatalogValueText.Number(rule.Number),
            rule => DisplayFormatter.FormatResource(title, CultureInfo.CurrentCulture, rule.Number));
        return [.. changes.Take(FormTemplateLimits.Changes)];
    }

    private static void Add<T>(List<FormTemplateChange> changes, FormTemplateChangeTarget target, IReadOnlyList<T> next,
        IReadOnlyList<T> previous, Func<T, string> key, Func<T, string> label)
    {
        var old = previous.Select((item, index) => (Item: item, Index: index)).ToDictionary(row => key(row.Item), StringComparer.Ordinal);
        var current = next.Select(key).ToHashSet(StringComparer.Ordinal);
        for (var index = 0; index < next.Count; index++)
        {
            var item = next[index];
            var id = key(item);
            if (!old.TryGetValue(id, out var original))
                changes.Add(new(FormTemplateChangeKind.Added, target, id, label(item)));
            else if (original.Index != index || !Same(original.Item, item))
                changes.Add(new(FormTemplateChangeKind.Changed, target, id, label(item)));
        }

        foreach (var item in previous.Where(item => !current.Contains(key(item))))
            changes.Add(new(FormTemplateChangeKind.Removed, target, key(item), label(item)));
    }

    private static bool Same<T>(T previous, T current) =>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(previous), JsonSerializer.SerializeToElement(current));

    private static IndexedRule[] IndexRules(IReadOnlyList<FormTemplateRule> rules) =>
        [.. rules.Select((rule, index) => new IndexedRule(index + 1, rule))];

    private sealed record IndexedRule(int Number, FormTemplateRule Rule);
}
