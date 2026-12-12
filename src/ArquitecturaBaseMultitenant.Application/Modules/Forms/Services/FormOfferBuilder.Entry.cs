using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Catalogs;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed partial class FormOfferBuilder
{
    public async Task<IReadOnlyDictionary<Guid, FormEntryQuestionOptionsResponse>> SummarizeEntryOptionsAsync(
        IReadOnlyList<(StructuredFormQuestion Question, HashSet<Guid> NumericFields)> questions, StructuredRecipient respondent,
        CancellationToken ct)
    {
        var summaries = new Dictionary<Guid, FormEntryQuestionOptionsResponse>();
        if (questions.Count == 0) return summaries;

        var catalogs = await catalogReader.ListEntryCatalogsAsync([.. questions.Select(item => item.Question.CatalogId!.Value).Distinct()], ct);
        var byId = catalogs.ToDictionary(row => row.Catalog.Id, row => row.Catalog);
        var states = await filtersPolicy.DecideStatesAsync([.. byId.Values], ct);
        var scope = new OfferScope(null);
        foreach (var row in catalogs) scope.Presentations.Add(row.Catalog.Id, row.Presentation);
        await recipientFilters.PreloadEntryRecipientOptionsAsync(questions.Select(item => item.Question), respondent, scope.Filters, ct);

        var manual = new List<EntryManualSummary>();
        var directory = new Dictionary<(FormCatalogSource Source, string Filters), FormEntryQuestionOptionsResponse>();
        var page = new FormEntryOptionsRequest { PageSize = FormEntryOptionsRequest.SummarySize };
        foreach (var (question, numericFields) in questions)
        {
            var catalogId = question.CatalogId!.Value;
            if (!byId.TryGetValue(catalogId, out var catalog) || states[catalogId].Reason is not null)
            {
                summaries.Add(question.FieldId, new(0, null, null));
                continue;
            }

            var filtered = await ResolveFiltersAsync(question, catalog, respondent, scope, ct);
            if (filtered.ProblemCode is not null)
            {
                summaries.Add(question.FieldId, new(0, null, filtered.DataName));
                continue;
            }

            if (catalog.Source != FormCatalogSource.Manual)
            {
                var key = (catalog.Source, catalog.Filters!.ToJson());
                if (!directory.TryGetValue(key, out var summary))
                {
                    var options = await ReadEntryDirectoryAsync(catalog, respondent, page, ct);
                    summary = new(options.TotalCount, options.TotalCount == 1 ? options.Items.SingleOrDefault() : null, null);
                    directory.Add(key, summary);
                }
                summaries.Add(question.FieldId, summary);
                continue;
            }

            var layout = await EntryLayoutAsync(question, catalog, numericFields, scope, ct);
            if (layout.IsSuccess) manual.Add(new(question.FieldId, catalogId, filtered.Match, layout.Value));
            else summaries.Add(question.FieldId, new(0, null, null));
        }

        await SummarizeEntryManualAsync(manual, summaries, scope, ct);
        return summaries;
    }

    private async Task SummarizeEntryManualAsync(List<EntryManualSummary> manual,
        Dictionary<Guid, FormEntryQuestionOptionsResponse> summaries, OfferScope scope, CancellationToken ct)
    {
        var groups = manual.GroupBy(item => (item.CatalogId, item.Match)).ToDictionary(group => group.First().FieldId);
        var queries = groups.Select(pair => new FormEntryCatalogOptionsQuery(pair.Key, pair.Value.Key.CatalogId, pair.Value.Key.Match,
            [.. pair.Value.SelectMany(item => item.Layout.Keys).Distinct(StringComparer.Ordinal)])).ToArray();
        var rows = await catalogReader.SummarizeEntryCatalogsAsync(queries, ct);
        var singles = new List<(EntryManualSummary Question, FormCatalogStoredItemRow Option)>();
        foreach (var row in rows)
        {
            foreach (var item in groups[row.Id])
            {
                if (row.SingleOption is { } single) singles.Add((item, single));
                else summaries.Add(item.FieldId, new(row.Total, null, null));
            }
        }

        if (singles.Count == 0) return;
        var visible = await presentations.BuildEntrySummariesAsync([.. singles.Select(item => (item.Question.Layout.Presentation, item.Option))],
            await CultureAsync(scope, ct), ct);
        foreach (var (item, display) in singles.Zip(visible))
            summaries.Add(item.Question.FieldId, new(1, FormatEntryOption(item.Option, display, item.Question.Layout.FormulaFields), null));
    }

    public async Task<Result<PagedResult<FormEntryOptionResponse>>> ReadEntryPageAsync(StructuredFormQuestion question,
        StructuredRecipient respondent, IReadOnlySet<Guid> numericFields, FormEntryOptionsRequest page, CancellationToken ct)
    {
        if (question.CatalogId is not { } catalogId) return FormEntryErrors.QuestionNotFound;
        if (await catalogReader.FindAsync(catalogId, ct) is not { IsActive: true } catalog)
            return FormOfferErrors.CatalogUnavailable;

        var states = await filtersPolicy.DecideStatesAsync([catalog], ct);
        if (states[catalogId].Reason is not null) return FormOfferErrors.CatalogUnavailable;
        var scope = new OfferScope(null);
        var filtered = await ResolveFiltersAsync(question, catalog, respondent, scope, ct, page.DependsOn);
        if (filtered.ProblemCode is { } problem)
            return problem == FormOfferErrors.RecipientDataMissingCode
                ? FormOfferErrors.RecipientDataMissing(filtered.DataName ?? string.Empty)
                : FormOfferErrors.FilterUnavailable;

        return catalog.Source == FormCatalogSource.Manual
            ? await ReadEntryManualAsync(question, catalog, filtered.Match, numericFields, page, scope, ct)
            : await ReadEntryDirectoryAsync(catalog, respondent, page, ct);
    }

    private async Task<Result<PagedResult<FormEntryOptionResponse>>> ReadEntryManualAsync(StructuredFormQuestion question,
        FormCatalogStoredRow catalog, string? match, IReadOnlySet<Guid> numericFields, FormEntryOptionsRequest request,
        OfferScope scope, CancellationToken ct)
    {
        var layout = await EntryLayoutAsync(question, catalog, numericFields, scope, ct);
        if (!layout.IsSuccess) return layout.Error;
        var page = await catalogReader.ListEntryOptionsAsync(catalog.Id, layout.Value.Keys, match, request, ct);
        return page.WithItems(await FormatEntryOptionsAsync(layout.Value, page.Items, scope, ct));
    }

    private async Task<Result<EntryLayout>> EntryLayoutAsync(StructuredFormQuestion question, FormCatalogStoredRow catalog,
        IReadOnlySet<Guid> numericFields, OfferScope scope, CancellationToken ct)
    {
        if (await PresentationAsync(catalog.Id, scope, ct) is not { } stored) return FormOfferErrors.CatalogUnavailable;
        var fields = FormCatalogField.ListFromJson(stored.FieldsJson);
        if (!TryResolveLayout(question.Presentation, stored.Presentation, fields, catalog.ValueType, out var layout))
            return FormOfferErrors.PresentationInvalid;

        var formulaFields = fields.Where(field => field.IsActive && numericFields.Contains(field.Id)
            && field.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber).ToArray();
        var keys = layout.Fields.Values.Concat(formulaFields).Select(field => field.Key).Distinct(StringComparer.Ordinal).ToArray();
        return new EntryLayout(layout, formulaFields, keys);
    }

    private async Task<IReadOnlyList<FormEntryOptionResponse>> FormatEntryOptionsAsync(EntryLayout layout,
        IReadOnlyList<FormCatalogStoredItemRow> options, OfferScope scope, CancellationToken ct)
    {
        if (options.Count == 0) return [];
        var visible = await presentations.BuildAsync(layout.Presentation, options, await CultureAsync(scope, ct), ct);
        return [.. options.Zip(visible, (item, display) => FormatEntryOption(item, display, layout.FormulaFields))];
    }

    private static FormEntryOptionResponse FormatEntryOption(FormCatalogStoredItemRow item, FormCatalogBuiltPresentation display,
        FormCatalogField[] fields) => new(item.Id, string.IsNullOrEmpty(display.Title) ? item.Text : display.Title,
        string.IsNullOrEmpty(display.Description) ? null : display.Description, ReadFormulaFields(item, fields));

    internal async Task<PagedResult<FormEntryOptionResponse>> ReadEntryDirectoryAsync(FormCatalogStoredRow catalog,
        StructuredRecipient respondent, PagedRequest page, CancellationToken ct, IReadOnlyList<Guid>? chosen = null)
    {
        var filters = catalog.Filters!;
        var offset = (page.Page - 1) * page.PageSize;
        if (catalog.Source == FormCatalogSource.Members)
        {
            var query = FormCatalogPreviewBuilder.MembersQueryForRecipient(filters, page.PageSize, respondent.UserId);
            var list = await memberDirectory.ListAsync(query with
            {
                Active = [.. query.Active, true],
                IncludedMemberIds = chosen ?? [],
                Offset = offset,
                Search = page.Search,
            }, ct);
            return new PagedResult<FormEntryOptionResponse>([.. list.Rows.Select(row => DirectoryOption(row.MemberId, row.Name, row.Details))],
                page.Page, page.PageSize, list.Total);
        }

        var contactsPage = await contacts.ListAsync(FormCatalogPreviewBuilder.ContactsQuery(filters, page.PageSize, recipientContactId: null) with
        {
            Offset = offset,
            Search = page.Search,
            IncludedContactIds = chosen ?? [],
        }, ct);
        var tags = filters.Detail == ContactsCatalogSource.Tags;
        return new PagedResult<FormEntryOptionResponse>([.. contactsPage.Contacts.Select(contact => DirectoryOption(contact.Id, contact.Name, tags ? contact.Tags : []))],
            page.Page, page.PageSize, contactsPage.Total);
    }

    private static FormEntryOptionResponse DirectoryOption(Guid id, string name, IReadOnlyList<string> details)
    {
        var formatted = FormCatalogPreviewBuilder.Option(name, details);
        return new FormEntryOptionResponse(id, formatted.Text, formatted.Detail, null);
    }

    private static Dictionary<Guid, string?>? ReadFormulaFields(FormCatalogStoredItemRow item, FormCatalogField[] fields)
    {
        if (fields.Length == 0) return null;
        var values = FormCatalogItem.FieldValuesFromJson(item.FieldValuesJson);
        return fields.ToDictionary(field => field.Id, field => CanonicalNumber(values.GetValueOrDefault(field.Key)));
    }

    private static string? CanonicalNumber(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDecimal(out var number) => FormCatalogValueText.Number(number),
        JsonValueKind.String when FormCatalogValueText.TryParseNumber(value.GetString()!, wholeNumber: false, out var number)
            => FormCatalogValueText.Number(number),
        _ => null,
    };

    private sealed record EntryLayout(FormCatalogPresentationLayout Presentation, FormCatalogField[] FormulaFields, string[] Keys);

    private sealed record EntryManualSummary(Guid FieldId, Guid CatalogId, string? Match, EntryLayout Layout);
}
