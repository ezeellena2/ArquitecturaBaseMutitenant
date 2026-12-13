using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormAuthoringBuilder(IRequestValidator validator, FormDraftEditor drafts, FormCatalogCreator catalogs,
    IFormReader forms, IFormAuthoringOutcomeRepository outcomes)
{
    public async Task<Result<StructuredAuthoringDraft>> BuildFormAsync(StructuredAuthoringRequest proposal, CancellationToken ct)
    {
        var parsed = FormAuthoringJson.Parse<CreateFormRequest>(proposal.Arguments, "form");
        if (parsed.IsFailure) return parsed.Error;
        var request = parsed.Value with
        {
            Prefix = NormalizePrefix(parsed.Value.Prefix, parsed.Value.Name),
            Reading = parsed.Value.Reading is { } reading ? reading with { WrittenByAi = true } : null,
        };
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        if (LocationOf(request.Questions) is { } forbidden) return forbidden;
        if (FormRecipientFilterPolicy.CheckShape(request.Questions) is { } malformed) return malformed;
        if (await outcomes.NameExistsAsync(FormAuthoringKind.Form, request.Name!, ct)) return FormProposalErrors.NameInUse;
        if (request.Prefix is null)
            request = request with { Prefix = FormDefinition.SuggestPrefix(request.Name, await forms.ListPrefixesAsync(ct)) };
        if (await forms.PrefixExistsAsync(request.Prefix!, null, ct)) return FormDefinitionErrors.PrefixTaken;
        var preview = FormDraftEditor.BuildNewDraft(request);
        if (preview.IsFailure) return preview.Error;
        var refs = await drafts.ValidateCatalogSourcesAsync(request.Questions, null, ct, requireActive: true);
        if (refs.IsFailure) return refs.Error;
        var filters = await drafts.DecideRecipientFiltersAsync(request.Questions, request.Audience!.Value, null, ct);
        if (filters.IsFailure) return filters.Error;
        var draft = preview.Value.ReadDraft();
        var content = new
        {
            name = preview.Value.Name,
            prefix = preview.Value.Prefix,
            audience = preview.Value.Audience,
            draft.SubmitLabel,
            questions = FormDraftEditor.ToQuestionResponses(draft.Questions, new Dictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>()),
            titles = FormDraftEditor.ToTitleResponses(draft.Titles),
            reading = FormReadingResponse.Of(draft.Reading),
        };
        return new StructuredAuthoringDraft(StructuredAuthoringKind.Form, FormAuthoringJson.Write(content), FormAuthoringJson.Write(request))
        {
            CorrectedPrefix = parsed.Value.Prefix is not null && parsed.Value.Prefix != request.Prefix ? request.Prefix : null,
            CatalogNames = refs.Value.Count == 0 ? null : refs.Value.ToDictionary(row => row.Key, row => row.Value.Name),
        };
    }

    public async Task<Result<StructuredAuthoringDraft>> BuildCatalogAsync(StructuredAuthoringRequest proposal, CancellationToken ct)
    {
        var parsed = FormAuthoringJson.Parse<CreateFormCatalogRequest>(proposal.Arguments, "catalog");
        if (parsed.IsFailure) return parsed.Error;
        var request = parsed.Value;
        if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
        if (request.Source == FormCatalogSource.Contacts) return FormProposalErrors.Invalid("source");
        if (request.SampleMemberId is not null) return FormProposalErrors.Invalid("sampleMemberId");
        if (request.SampleContactId is not null) return FormProposalErrors.Invalid("sampleContactId");
        if (await outcomes.NameExistsAsync(FormAuthoringKind.Catalog, request.Name!, ct)) return FormProposalErrors.NameInUse;
        var preview = await catalogs.PreviewAsync(request, ct);
        if (preview.IsFailure) return preview.Error;
        var catalog = preview.Value.Catalog;
        if (proposal.Arguments.TryGetProperty("columns", out _)) return FormCatalogSpreadsheetAuthoringBuilder.BuildNew(proposal, catalog, request);
        var content = new
        {
            catalog.Name,
            catalog.Description,
            catalog.ValueType,
            catalog.Source,
            fields = catalog.ReadFields().Where(field => field.IsActive).Select(field => new { field.Key, field.Name, field.Type }),
            columns = new[] { "code", "text", "detail", "value" },
            rows = (request.Items ?? []).Take(3).Select(item => new { item.Code, item.Text, item.Detail, item.Value }),
            total = request.Items?.Count ?? 0,
        };
        return new StructuredAuthoringDraft(StructuredAuthoringKind.Catalog, FormAuthoringJson.Write(content), FormAuthoringJson.Write(request));
    }

    private static ValidationError? LocationOf(IReadOnlyList<FormQuestionInput>? questions)
    {
        for (var index = 0; index < (questions?.Count ?? 0); index++)
            if (questions![index]?.Type == FormQuestionType.Location) return FormProposalErrors.Invalid($"questions.{index}.type");
        return null;
    }

    internal static string? NormalizePrefix(string? value, string? name)
    {
        if (value is null || FormDefinition.IsValidPrefix(value)) return value;
        var normalized = string.Concat(IdentifierNormalizer.FoldDiacritics(value)
            .Where(char.IsAsciiLetterOrDigit).Take(FormsTextLimits.FormPrefix)).ToUpperInvariant();
        if (normalized.Length == 0) return FormDefinition.SuggestPrefix(name);
        return char.IsAsciiLetterUpper(normalized[0])
            ? normalized
            : FormDefinition.SuggestPrefix(name)[0] + normalized[..Math.Min(normalized.Length, FormsTextLimits.FormPrefix - 1)];
    }
}
