using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormOfferBuilder
{
    internal async Task<Dictionary<Guid, HashSet<Guid>>> FindRetainedChoicesAsync(IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyDictionary<Guid, FormRecordValueResponse?> answers, IReadOnlyList<FormRecordItemResponse> rows,
        StructuredRecipient respondent, CancellationToken ct)
    {
        var byField = answers.Concat(rows.SelectMany(row => row.Values))
            .Where(pair => pair.Value is FormRecordChoicesValueResponse)
            .ToLookup(pair => pair.Key, pair => (FormRecordChoicesValueResponse)pair.Value!);
        var candidates = questions.Where(question => question.CatalogId is not null && byField.Contains(question.FieldId)).ToArray();
        var retained = new Dictionary<Guid, HashSet<Guid>>();
        if (candidates.Length == 0) return retained;

        var structured = candidates.Select(FormStructuredVersionBuilder.MapQuestion).ToArray();
        var catalogs = await catalogReader.ListEntryCatalogsAsync([.. candidates.Select(question => question.CatalogId!.Value).Distinct()], ct);
        var byCatalog = catalogs.ToDictionary(row => row.Catalog.Id, row => row.Catalog);
        var states = await filtersPolicy.DecideStatesAsync([.. byCatalog.Values], ct);
        var scope = new OfferScope(null);
        foreach (var row in catalogs) scope.Presentations.Add(row.Catalog.Id, row.Presentation);
        await recipientFilters.PreloadEntryRecipientOptionsAsync(structured, respondent, scope.Filters, ct);

        var chosenByField = candidates.ToDictionary(question => question.FieldId,
            question => byField[question.FieldId].SelectMany(answer => answer.Choices).Select(choice => choice.Id).Distinct().ToArray());
        var manualIds = byCatalog.Values.Where(catalog => catalog.Source == FormCatalogSource.Manual).Select(catalog => catalog.Id).ToArray();
        var found = await catalogReader.ListCorrectionOptionsAsync(manualIds, [.. chosenByField.Values.SelectMany(ids => ids).Distinct()], ct);
        var manual = found.ToDictionary(row => (row.CatalogId, row.Id));
        var catalogFields = questions.Where(question => question.CatalogId is not null).Select(question => question.FieldId).ToHashSet();
        foreach (var question in candidates)
        {
            var ids = chosenByField[question.FieldId];
            retained[question.FieldId] = [];
            if (!byCatalog.TryGetValue(question.CatalogId!.Value, out var catalog) || states[catalog.Id].Reason is not null) continue;
            var source = question.DependsOnFieldId;
            var selected = SourceAnswer(source, answers, catalogFields, retained);
            if (source is not null && selected is null) continue;
            var filtered = await ResolveFiltersAsync(FormStructuredVersionBuilder.MapQuestion(question), catalog, respondent, scope, ct, selected);
            if (filtered.ProblemCode is not null) continue;

            retained[question.FieldId] = catalog.Source == FormCatalogSource.Manual
                ? ids.Where(id => manual.TryGetValue((catalog.Id, id), out var option)
                    && FormOfferFilterResolver.MatchesEntrySource(FormCatalogItem.FieldValuesFromJson(option.FieldValuesJson), filtered.Match)).ToHashSet()
                : (await ResolveDirectoryEntrySelectionsAsync(catalog, respondent, ids, ct)).Keys.ToHashSet();
        }
        return retained;
    }

    private static Guid? SourceAnswer(Guid? source, IReadOnlyDictionary<Guid, FormRecordValueResponse?> answers,
        HashSet<Guid> catalogFields, Dictionary<Guid, HashSet<Guid>> retained) =>
        source is { } field && answers.GetValueOrDefault(field) is FormRecordChoicesValueResponse { Choices: [{ Id: var id }] }
            && (!catalogFields.Contains(field) || retained.GetValueOrDefault(field)?.Contains(id) == true) ? id : null;
}
