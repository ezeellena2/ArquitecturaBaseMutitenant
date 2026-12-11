using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormOfferBuilder
{
    public async Task<Result> ResolveEntrySelectionsAsync(FormRecordCapturePlan plan, StructuredRecipient respondent,
        FormRecordCatalogContext locked, CancellationToken ct)
    {
        var questions = plan.Questions.Concat(plan.Rows.Count == 0 ? [] : plan.RowQuestions)
            .Where(question => question.CatalogId is not null).ToArray();
        if (questions.Length == 0) return Result.Success();

        var catalogs = await LoadCatalogsAsync(questions.Select(FormStructuredVersionBuilder.MapQuestion).ToList(), ct);
        var states = await filtersPolicy.DecideStatesAsync([.. catalogs.Values], ct);
        var scope = new OfferScope(null);
        var groups = new[] { plan.Values }.Concat(plan.Rows).ToArray();
        var byFieldId = plan.ValuesByField();
        foreach (var question in questions)
        {
            var catalogId = question.CatalogId!.Value;
            var chosen = byFieldId[question.FieldId].SelectMany(answer => answer.Choices ?? []).Select(option => option.ChoiceId).Distinct().ToArray();
            if (chosen.Length == 0 && question.RecipientFilters is not { Count: > 0 }) continue;
            if (!catalogs.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
                return SelectionError(question, groups, FormRecordErrors.OptionWithdrawn(question.Label));

            Guid? answer = question.DependsOnFieldId is { } source
                && plan.Values.GetValueOrDefault(source)?.Choices is [{ ChoiceId: var selectedOrigin }] ? selectedOrigin : null;
            if (question.DependsOnFieldId is not null && answer is null && chosen.Length == 0) continue;
            var filter = await ResolveFiltersAsync(FormStructuredVersionBuilder.MapQuestion(question), catalog, respondent, scope, ct, answer);
            if (filter.ProblemCode is { } code)
                return SelectionError(question, groups, code == FormOfferErrors.RecipientDataMissingCode
                    ? FormOfferErrors.RecipientDataMissing(filter.DataName ?? string.Empty)
                    : FormRecordErrors.OptionWithdrawn(question.Label));
            if (chosen.Length == 0) continue;

            var options = catalog.Source == FormCatalogSource.Manual
                ? await ResolveManualEntrySelectionsAsync(question, catalog, locked, chosen, filter.Match, scope, ct)
                : await ResolveDirectoryEntrySelectionsAsync(catalog, respondent, chosen, ct);
            if (options.Count != chosen.Length)
                return SelectionError(question, groups, FormRecordErrors.OptionWithdrawn(question.Label), options);

            foreach (var group in groups)
            {
                if (group.GetValueOrDefault(question.FieldId) is { Choices: { Count: > 0 } selected } submitted)
                    group[question.FieldId] = submitted with { Choices = [.. selected.Select(option => options[option.ChoiceId])] };
            }
        }

        return Result.Success();
    }

    private async Task<Dictionary<Guid, StructuredChosenOption>> ResolveManualEntrySelectionsAsync(FormDraftQuestion question,
        FormCatalogStoredRow catalog, FormRecordCatalogContext locked, Guid[] chosen, string? match, OfferScope scope, CancellationToken ct)
    {
        if (await PresentationAsync(catalog.Id, scope, ct) is not { } stored
            || !TryResolveLayout(FormStructuredVersionBuilder.MapQuestion(question).Presentation, stored.Presentation,
                FormCatalogField.ListFromJson(stored.FieldsJson), catalog.ValueType, out var layout)) return [];

        var rows = chosen.Select(option => locked.Items.GetValueOrDefault((catalog.Id, option)))
            .Where(item => item is { IsActive: true } && FormOfferFilterResolver.MatchesEntrySource(item.ReadFieldValues(), match))
            .Select(item => new FormCatalogStoredItemRow(item!.Id, item.Code, item.CodeNormalized, item.Text, item.Detail,
                FormCatalogValueText.Of(item.DateValue, item.NumberValue), item.Position, item.IsActive, item.FieldValuesJson))
            .ToArray();
        var shown = await presentations.BuildAsync(layout, rows, await CultureAsync(scope, ct), ct);
        return rows.Zip(shown, (row, item) => new StructuredChosenOption(row.Id,
            string.IsNullOrEmpty(item.Title) ? row.Text : item.Title, catalog.Id, row.Code,
            string.IsNullOrEmpty(item.Description) ? null : item.Description, row.Value)).ToDictionary(option => option.ChoiceId);
    }

    private async Task<Dictionary<Guid, StructuredChosenOption>> ResolveDirectoryEntrySelectionsAsync(FormCatalogStoredRow catalog,
        StructuredRecipient respondent, Guid[] chosen, CancellationToken ct)
    {
        var page = await ReadEntryDirectoryAsync(catalog, respondent, new FormEntryOptionsRequest { PageSize = chosen.Length }, ct, chosen);
        return page.Items.ToDictionary(option => option.Id,
            option => new StructuredChosenOption(option.Id, option.Text, catalog.Id, Detail: option.Detail));
    }

    private static Error SelectionError(FormDraftQuestion question, Dictionary<Guid, StructuredCapturedValue>[] groups, Error error,
        Dictionary<Guid, StructuredChosenOption>? eligible = null)
    {
        if (question.RowsOf is not { } block) return FormEntryErrors.At($"questions.{question.FieldId:D}", error);
        var index = Array.FindIndex(groups, 1, group => group.GetValueOrDefault(question.FieldId)?.Choices is { Count: > 0 } chosen
            && (eligible is null || chosen.Any(choice => !eligible.ContainsKey(choice.ChoiceId))));
        return FormEntryErrors.At($"questions.{block:D}.{Math.Max(0, index - 1)}.{question.FieldId:D}", error);
    }
}
