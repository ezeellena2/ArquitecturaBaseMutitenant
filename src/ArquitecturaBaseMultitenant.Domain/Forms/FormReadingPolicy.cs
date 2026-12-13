using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

public static class FormReadingPolicy
{
    internal static FormReading ResolveClientFields(FormReading reading, IReadOnlyList<FormDraftQuestionInput> inputs,
        IReadOnlyList<FormDraftQuestion> questions)
    {
        var ids = inputs.Zip(questions).Where(row => row.First.ClientFieldId.HasValue)
            .ToDictionary(row => row.First.ClientFieldId!.Value, row => row.Second.FieldId);
        if (ids.Count == 0 || reading.Fields is null || reading.DuplicateFieldIds is null) return reading;
        Guid Resolve(Guid id) => ids.GetValueOrDefault(id, id);
        return reading with
        {
            Fields = [.. reading.Fields.Select(field => field is null ? null! : field with { FieldId = Resolve(field.FieldId) })],
            DuplicateFieldIds = [.. reading.DuplicateFieldIds.Select(Resolve)],
            AttachmentFieldId = reading.AttachmentFieldId is { } attachment ? Resolve(attachment) : null,
        };
    }

    public static Result<FormReading> Validate(FormReading requested, FormDraft draft, FormReading? previous = null)
    {
        if (string.IsNullOrWhiteSpace(requested.Recognition) || requested.Recognition.Length > TextLimits.Description)
            return FormDraftErrors.ReadingInvalid("reading.recognition");
        if (requested.Fields is null || requested.Fields.Count > FormDraft.MaxQuestions)
            return FormDraftErrors.ReadingInvalid("reading.fields");
        if (requested.DuplicateFieldIds is null || requested.DuplicateFieldIds.Count > FormDraft.MaxQuestions)
            return FormDraftErrors.ReadingInvalid("reading.duplicateFieldIds");

        var questions = draft.Questions.ToDictionary(question => question.FieldId);
        var locks = (previous?.Fields ?? []).Where(field => field.LockedValidations is { Count: > 0 })
            .ToDictionary(field => field.FieldId, field => field.LockedValidations!);
        var found = new HashSet<Guid>();
        var fields = new List<FormReadingField>(requested.Fields.Count);
        for (var index = 0; index < requested.Fields.Count; index++)
        {
            var field = requested.Fields[index];
            if (field is null || !found.Add(field.FieldId) || !questions.TryGetValue(field.FieldId, out var question)
                || !AllowsExtraction(question)) return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.fieldId");
            var validated = ValidateField(field, question, locks.GetValueOrDefault(field.FieldId), index);
            if (validated.IsFailure) return validated.Error;
            fields.Add(validated.Value);
        }
        if (locks.Keys.Any(id => questions.ContainsKey(id) && !found.Contains(id))) return FormDraftErrors.ReadingInvalid("reading.fields");
        if (requested.DuplicateFieldIds.Distinct().Count() != requested.DuplicateFieldIds.Count || !requested.DuplicateFieldIds.All(found.Contains))
            return FormDraftErrors.ReadingInvalid("reading.duplicateFieldIds");
        if (requested.AttachmentFieldId is { } attachment && (!questions.TryGetValue(attachment, out var file) || !AllowsAttachment(file)))
            return FormDraftErrors.ReadingInvalid("reading.attachmentFieldId");

        return requested with { Recognition = requested.Recognition.Trim(), Fields = fields };
    }

    /// <summary>Al cambiar preguntas sin mandar lectura, se quitan asociaciones a preguntas que ya no existen.</summary>
    public static FormReading? KeepForExistingFields(FormReading? previous, IReadOnlyList<FormDraftQuestion> questions)
    {
        if (previous is null) return null;
        var live = questions.Where(AllowsExtraction).ToDictionary(question => question.FieldId, question => question.Type);
        var fields = previous.Fields.Where(field => live.TryGetValue(field.FieldId, out var type) && MatchesSource(field.Data, type)).ToArray();
        var ids = fields.Select(field => field.FieldId).ToHashSet();
        return previous with
        {
            Fields = fields,
            DuplicateFieldIds = [.. previous.DuplicateFieldIds.Where(ids.Contains)],
            AttachmentFieldId = questions.Any(question => question.FieldId == previous.AttachmentFieldId && AllowsAttachment(question))
                ? previous.AttachmentFieldId : null,
        };
    }

    private static bool AllowsExtraction(FormDraftQuestion question) => CanDefault(question)
        && question.Type is FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Number or FormQuestionType.Date
            or FormQuestionType.YesNo or FormQuestionType.Email or FormQuestionType.Choice;

    private static bool AllowsAttachment(FormDraftQuestion question) => CanDefault(question)
        && question.Type is FormQuestionType.Document or FormQuestionType.Photo;

    private static bool CanDefault(FormDraftQuestion question) =>
        question.RowsOf is null && question.DependsOnFieldId is null && question.VisibleIf is not { Count: > 0 };

    private static Result<FormReadingField> ValidateField(FormReadingField field, FormDraftQuestion question,
        IReadOnlyList<FormFixedValidation>? locked, int index)
    {
        if (string.IsNullOrWhiteSpace(field.Data) || field.Data.Length > TextLimits.Description)
            return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.data");
        var data = field.Data.Trim();
        if (!MatchesSource(data, question.Type)) return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.data");
        if (field.Validations is null || field.Validations.Count > Enum.GetValues<FormFixedValidation>().Length
            || field.Validations.Distinct().Count() != field.Validations.Count || field.Validations.Any(rule => !Matches(rule, question.Type))
            || locked?.Any(rule => !field.Validations.Contains(rule)) == true
            || StructuredChatPrefillData.IsChatData(data) && field.Validations.Count > 0)
            return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.validations");
        if (field.CatalogMatch is { } match && (question.Type != FormQuestionType.Choice || match.CatalogId != question.CatalogId
            || match.CatalogId == Guid.Empty || match.CatalogFieldId == Guid.Empty))
            return FormDraftErrors.ReadingInvalid($"reading.fields.{index}.catalogMatch");
        return field with { Data = data, LockedValidations = locked };
    }

    private static bool MatchesSource(string data, FormQuestionType type) =>
        !StructuredChatPrefillData.IsChatData(data) || type is FormQuestionType.ShortText or FormQuestionType.LongText;

    private static bool Matches(FormFixedValidation rule, FormQuestionType type) => rule switch
    {
        FormFixedValidation.CbuCvu or FormFixedValidation.TaxId => type is FormQuestionType.ShortText or FormQuestionType.LongText,
        FormFixedValidation.BankFromAccount => type is FormQuestionType.ShortText or FormQuestionType.LongText or FormQuestionType.Choice,
        FormFixedValidation.Amount => type == FormQuestionType.Number,
        FormFixedValidation.Date => type == FormQuestionType.Date,
        _ => false,
    };
}
