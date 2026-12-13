using System.Collections.Frozen;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Traduce un borrador, una versión sellada o una versión publicada leída al modelo neutral del canal estructurado, y un problema del
/// canal a la respuesta de «Comprobar» (E14, §6.3 y B5). Es la única traducción: la usan la comprobación, la publicación, la vista
/// oficial y «Mandar formulario».
/// </summary>
internal static class FormStructuredVersionBuilder
{
    public static StructuredFormVersion ToStructuredVersion(Guid definitionId, Guid versionId, int number, string prefix,
        string name, FormDraft draft, string contentHash)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(contentHash);
        return Build(definitionId, versionId, number, prefix, name, draft.Audience, draft.SubmitLabel,
            draft.Questions, draft.Titles, contentHash, appOnly: draft.AppOnly, reading: draft.Reading);
    }

    public static StructuredFormVersion ToStructuredVersion(FormVersion version, string prefix)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(prefix);
        return Build(version.DefinitionId, version.Id, version.Number, prefix, version.Name, version.Audience,
            version.SubmitLabel, version.ReadQuestions(), version.ReadTitles(), version.ContentHash, version.ReadMaxFileBytes(),
            version.AppOnly, version.PublishedWithoutNumber, version.ReadReading());
    }

    public static StructuredFormVersion ToStructuredVersion(FormStoredPublishedVersionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return Build(
            row.DefinitionId,
            row.VersionId,
            row.Number,
            row.Prefix,
            row.Name,
            row.Audience,
            row.SubmitLabel,
            FormDraft.QuestionsFromJson(row.QuestionsJson),
            FormDraft.TitlesFromJson(row.TitlesJson),
            row.ContentHash,
            row.MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB, row.AppOnly, row.PublishedWithoutNumber,
            FormReading.Read(row.ReadingJson));
    }

    public static FormPublicationIssueResponse ToIssueResponse(StructuredFormIssue issue) =>
        new(issue.FieldId, issue.TitleId, issue.ChoiceId, issue.Path, issue.Code, issue.Limit, issue.Length, issue.Reason, issue.Minimum, WhatsApp: true);

    private static StructuredFormVersion Build(Guid definitionId, Guid versionId, int number, string prefix,
        string name, FormAudience audience, string submitLabel, IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyList<FormDraftTitle> titles, string contentHash, int? maxFileBytes = null, bool appOnly = false, bool publishedWithoutNumber = false,
        FormReading? reading = null) =>
        new(
            definitionId,
            versionId,
            number,
            prefix,
            name,
            MapAudience(audience),
            submitLabel,
            [.. questions.Select(MapQuestion)],
            [.. titles.Select(title => new StructuredSectionTitle(title.TitleId, title.Text, title.Start))],
            contentHash,
            maxFileBytes, appOnly, publishedWithoutNumber)
        {
            ReadsDocuments = reading is not null,
            DocumentAttachmentFieldId = reading?.AttachmentFieldId,
            ChatPrefillFields = reading is null ? FrozenDictionary<Guid, string>.Empty : reading.Fields
                .Where(field => StructuredChatPrefillData.IsChatData(field.Data)).ToFrozenDictionary(field => field.FieldId, field => field.Data),
        };

    internal static StructuredFormAudience MapAudience(FormAudience audience) => audience switch
    {
        FormAudience.Employees => StructuredFormAudience.Employees,
        FormAudience.Customers => StructuredFormAudience.Customers,
        _ => StructuredFormAudience.Both,
    };

    private static StructuredQuestionType MapQuestionType(FormQuestionType type) => type switch
    {
        FormQuestionType.ShortText => StructuredQuestionType.ShortText,
        FormQuestionType.LongText => StructuredQuestionType.LongText,
        FormQuestionType.Number => StructuredQuestionType.Number,
        FormQuestionType.Date => StructuredQuestionType.Date,
        FormQuestionType.YesNo => StructuredQuestionType.YesNo,
        FormQuestionType.Choice => StructuredQuestionType.Choice,
        FormQuestionType.MultiChoice => StructuredQuestionType.MultiChoice,
        FormQuestionType.Photo => StructuredQuestionType.Photo,
        FormQuestionType.Document => StructuredQuestionType.Document,
        FormQuestionType.Calculation => StructuredQuestionType.Calculation,
        FormQuestionType.Rows => StructuredQuestionType.Rows,
        FormQuestionType.Location => StructuredQuestionType.Location,
        FormQuestionType.Email => StructuredQuestionType.Email,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    internal static StructuredFormQuestion MapQuestion(FormDraftQuestion question) =>
        new(
            question.FieldId,
            MapQuestionType(question.Type),
            question.Label,
            question.Help,
            question.Required,
            question.MaxLength,
            question.Decimals,
            question.MinSelections,
            question.MaxSelections,
            question.CatalogId,
            question.Presentation is null ? null : new StructuredOptionPresentation(question.Presentation.Title, question.Presentation.Description),
            [.. question.Options.Select(option => new StructuredQuestionChoice(option.ChoiceId, option.Label))],
            MapFilters(question.RecipientFilters),
            question.PhotoSource switch
            {
                FormPhotoSource.CameraOrGallery => StructuredPhotoSource.CameraOrGallery,
                FormPhotoSource.CameraOnly => StructuredPhotoSource.CameraOnly,
                _ => null,
            },
            question.MinFiles,
            question.MaxFiles,
            question.VisibleIf is null
                ? null
                : [.. question.VisibleIf.Select(condition => new StructuredFormCondition(condition.FieldId, condition.Operator, condition.Values))],
            question.Rows is null ? null : new StructuredFormRowsRange(question.Rows.MinRows, question.Rows.MaxRows),
            question.RowsOf,
            MapCalculation(question.Calculation));

    private static StructuredFormCalculation? MapCalculation(FormCalculation? calculation) => calculation is null ? null : new(
        [.. calculation.Tokens.Select(token => new StructuredFormulaToken(token.Kind.ToString(), token.Number, token.FieldId,
            token.CatalogFieldId, token.Operator?.ToString()))], calculation.Currency, calculation.Decimals);

    /// <summary>Los filtros por destinatario de la pregunta (E16): el fijo con su valor y el según quien lo recibe con su dato.</summary>
    private static IReadOnlyList<StructuredOptionFilter>? MapFilters(IReadOnlyList<FormRecipientFilter>? filters) =>
        filters is not { Count: > 0 }
            ? null
            : [.. filters.Select(filter => new StructuredOptionFilter(filter.FieldId,
                filter.Mode == FormRecipientFilterMode.Recipient ? filter.PersonDataId : null,
                filter.Mode == FormRecipientFilterMode.Fixed ? filter.Value : null,
                filter.SourceFieldId))];
}
