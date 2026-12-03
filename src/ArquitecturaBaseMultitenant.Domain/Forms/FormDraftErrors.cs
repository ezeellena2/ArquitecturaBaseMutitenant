using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores del borrador de un formulario y sus preguntas (E14, §4); los textos están en FormsTexts.</summary>
public static class FormDraftErrors
{
    public const string QuestionInvalidCode = "Forms.Draft.QuestionInvalid";
    public static Error QuestionInvalid(int index) =>
        Field(QuestionInvalidCode, "Check this question.", $"questions.{index}", ErrorType.Validation);

    public const string TooManyQuestionsCode = "Forms.Draft.TooManyQuestions";
    public static readonly Error TooManyQuestions =
        Field(TooManyQuestionsCode, "Up to 40 questions.", "questions", ErrorType.Validation);

    public const string TooManyOptionsCode = "Forms.Draft.TooManyOptions";
    public static Error TooManyOptions(int index) =>
        Field(TooManyOptionsCode, "Up to 50 options; 20 for several.", $"questions.{index}.options", ErrorType.Validation);

    public const string CatalogUnavailableCode = "Forms.Draft.CatalogUnavailable";
    public static Error CatalogUnavailable(int index) =>
        Field(CatalogUnavailableCode, "This catalog can't be used.", $"questions.{index}.catalogId", ErrorType.Validation);

    public const string CatalogTooLargeCode = "Forms.Draft.CatalogTooLarge";
    public static Error CatalogTooLarge(int index) =>
        Field(CatalogTooLargeCode, "It exceeds WhatsApp's limit.", $"questions.{index}.catalogId", ErrorType.Validation);

    public const string CatalogPresentationInvalidCode = "Forms.Draft.CatalogPresentationInvalid";
    public static Error CatalogPresentationInvalid(int index) =>
        Field(CatalogPresentationInvalidCode, "An option is empty or too long.", $"questions.{index}.presentation", ErrorType.Validation);

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}
