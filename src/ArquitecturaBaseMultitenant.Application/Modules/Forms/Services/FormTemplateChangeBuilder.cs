using System.Globalization;
using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal static class FormTemplateChangeBuilder
{
    public static IReadOnlyList<FormTemplateChange> Build(FormTemplateDraft latest, FormTemplateDraft? previous, bool categoryChanged = false)
    {
        var changes = new List<FormTemplateChange>();
        if (previous is not null) AddSettings(changes, latest, previous, categoryChanged);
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
        Add(changes, FormTemplateChangeTarget.Reading, ReadingOf(latest), ReadingOf(previous),
            _ => "reading", _ => FormsTexts.Get("Forms.Template.ChangeReading"));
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

    /// <summary>Lo que no es una pregunta, un catálogo ni una regla también se publica: cada dato cambiado es una línea.</summary>
    private static void AddSettings(List<FormTemplateChange> changes, FormTemplateDraft latest, FormTemplateDraft previous, bool categoryChanged)
    {
        void Setting(string key, bool changed)
        {
            if (changed) changes.Add(new(FormTemplateChangeKind.Changed, FormTemplateChangeTarget.Setting, key,
                FormsTexts.Get("Forms.Template.ChangeSetting." + key)));
        }

        Setting("name", !string.Equals(latest.Name?.Trim(), previous.Name?.Trim(), StringComparison.Ordinal));
        Setting("category", categoryChanged);
        Setting("description", !string.Equals(latest.Description, previous.Description, StringComparison.Ordinal));
        Setting("suggestedPrefix", !string.Equals(latest.SuggestedPrefix, previous.SuggestedPrefix, StringComparison.Ordinal));
        Setting("submitLabel", !string.Equals(latest.SubmitLabel, previous.SubmitLabel, StringComparison.Ordinal));
        Setting("audience", latest.Audience != previous.Audience);
        Setting("titles", !Same(latest.Titles, previous.Titles));
        Setting("pdfDesign", !Same(latest.PdfDesign, previous.PdfDesign));
    }

    private static bool Same<T>(T previous, T current) =>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(previous), JsonSerializer.SerializeToElement(current));

    private static IndexedRule[] IndexRules(IReadOnlyList<FormTemplateRule> rules) =>
        [.. rules.Select((rule, index) => new IndexedRule(index + 1, rule))];

    private static FormReadingResponse[] ReadingOf(FormTemplateDraft? template) => template?.Reading is { } reading ? [reading] : [];

    private sealed record IndexedRule(int Number, FormTemplateRule Rule);
}
