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
        if (await PresentationAsync(catalog.Id, scope, ct) is not { } stored) return FormOfferErrors.CatalogUnavailable;
        var fields = FormCatalogField.ListFromJson(stored.FieldsJson);
        if (!TryResolveLayout(question.Presentation, stored.Presentation, fields, catalog.ValueType, out var layout))
            return FormOfferErrors.PresentationInvalid;

        var formulaFields = fields.Where(field => field.IsActive && numericFields.Contains(field.Id)
            && field.Type is FormCatalogFieldType.WholeNumber or FormCatalogFieldType.DecimalNumber).ToArray();
        var keys = layout.Fields.Values.Concat(formulaFields).Select(field => field.Key).Distinct(StringComparer.Ordinal).ToArray();
        var page = await catalogReader.ListEntryOptionsAsync(catalog.Id, keys, match, request, ct);
        if (page.Items.Count == 0) return page.WithItems<FormEntryOptionResponse>([]);
        var visible = await presentations.BuildAsync(layout, page.Items, await CultureAsync(scope, ct), ct);
        return page.WithItems<FormEntryOptionResponse>([.. page.Items.Zip(visible, (item, display) =>
            new FormEntryOptionResponse(item.Id, string.IsNullOrEmpty(display.Title) ? item.Text : display.Title,
                string.IsNullOrEmpty(display.Description) ? null : display.Description,
                ReadFormulaFields(item, formulaFields)))]);
    }

    private async Task<PagedResult<FormEntryOptionResponse>> ReadEntryDirectoryAsync(FormCatalogStoredRow catalog,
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
}
