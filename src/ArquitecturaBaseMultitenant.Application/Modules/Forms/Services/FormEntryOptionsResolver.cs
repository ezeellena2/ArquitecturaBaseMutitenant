using System.Collections.ObjectModel;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Forma de carga de la versión sellada y páginas de sus preguntas de catálogo.</summary>
internal sealed class FormEntryOptionsResolver(FormOfferBuilder offers, FormOfferFilterResolver filters)
{
    public async Task<FormEntryResponse> DescribeAsync(FormStoredPublishedVersionRow version, StructuredRecipient respondent,
        CancellationToken ct)
    {
        var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
        var described = FormDraftEditor.ToQuestionResponses(questions,
            ReadOnlyDictionary<Guid, IReadOnlyList<FormRecipientFilterResponse>>.Empty);
        var metadata = new List<FormEntryQuestionResponse>(questions.Count);
        for (var index = 0; index < questions.Count; index++)
        {
            var question = described[index];
            var source = questions[index].DependsOnFieldId;
            var options = question.CatalogId is null || source.HasValue ? null : await SummarizeAsync(questions[index], questions, respondent, ct);
            metadata.Add(new FormEntryQuestionResponse(question.FieldId, question.Type, question.Label, question.Help,
                question.Required, question.MaxLength, question.Decimals, question.MinSelections, question.MaxSelections,
                question.CatalogId, question.Presentation, question.PhotoSource, question.MinFiles, question.MaxFiles,
                question.VisibleIf, question.Calculation, question.Rows, question.RowsOf)
            {
                Choices = question.Options.Count == 0 ? null : question.Options,
                Options = options,
                DependsOnFieldId = source,
            });
        }

        return new FormEntryResponse(version.VersionId, version.Number, version.Name, version.SubmitLabel,
            version.MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB, metadata,
            FormDraftEditor.ToTitleResponses(FormDraft.TitlesFromJson(version.TitlesJson)));
    }

    public Task<Result<PagedResult<FormEntryOptionResponse>>> ListAsync(FormStoredPublishedVersionRow version, Guid fieldId,
        StructuredRecipient respondent, FormEntryOptionsRequest request, CancellationToken ct)
    {
        var questions = FormDraft.QuestionsFromJson(version.QuestionsJson);
        var question = questions.SingleOrDefault(item => item.FieldId == fieldId && item.CatalogId is not null);
        return question is null
            ? Task.FromResult<Result<PagedResult<FormEntryOptionResponse>>>(FormEntryErrors.QuestionNotFound)
            : ReadAsync(question, questions, respondent, request, ct);
    }

    private async Task<FormEntryQuestionOptionsResponse> SummarizeAsync(FormDraftQuestion question,
        IReadOnlyList<FormDraftQuestion> questions, StructuredRecipient respondent, CancellationToken ct)
    {
        var result = await ReadAsync(question, questions, respondent, new FormEntryOptionsRequest { PageSize = 1 }, ct);
        if (result.IsSuccess)
            return new(result.Value.TotalCount, result.Value.TotalCount == 1 ? result.Value.Items.SingleOrDefault() : null, null);
        var missing = result.Error.Metadata?.GetValueOrDefault(FormOfferErrors.DataNameKey) as string;
        return new(0, null, missing);
    }

    private async Task<Result<PagedResult<FormEntryOptionResponse>>> ReadAsync(FormDraftQuestion question,
        IReadOnlyList<FormDraftQuestion> questions, StructuredRecipient respondent, FormEntryOptionsRequest request, CancellationToken ct)
    {
        if (question.DependsOnFieldId is { } source)
        {
            if (request.DependsOn is not { } selected)
                return new PagedResult<FormEntryOptionResponse>([], request.Page, request.PageSize, 0);
            if (!await filters.AllowsEntrySourceAsync(questions, source, selected, respondent, ct))
                return FormOfferErrors.FilterUnavailable;
        }

        var fields = questions.Where(item => item.Calculation is not null).SelectMany(item => item.Calculation!.Tokens)
            .Where(token => token.Kind == FormFormulaTokenKind.CatalogField && token.FieldId == question.FieldId && token.CatalogFieldId is not null)
            .Select(token => token.CatalogFieldId!.Value).ToHashSet();
        return await offers.ReadEntryPageAsync(FormStructuredVersionBuilder.MapQuestion(question), respondent, fields, request, ct);
    }
}
