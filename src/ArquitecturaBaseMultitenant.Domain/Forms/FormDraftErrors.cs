using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>Errores del borrador de un formulario y sus preguntas (E14, §4, y sus filtros, E16); los textos están en FormsTexts.</summary>
public static class FormDraftErrors
{
    public const string ReadingInvalidCode = "Forms.Draft.ReadingInvalid";
    public static Error ReadingInvalid(string field) =>
        Field(ReadingInvalidCode, "Check the document reading.", field, ErrorType.Validation);

    public const string AppOnlyForCustomersCode = "Forms.Draft.AppOnlyForCustomers";
    public static readonly Error AppOnlyForCustomers =
        Field(AppOnlyForCustomersCode, "Customers answer only on WhatsApp.", "appOnly", ErrorType.Validation);

    public const string TooManyFilesCode = "Forms.Draft.TooManyFiles";
    public static Error TooManyFiles(int count) => Field(TooManyFilesCode,
        "A response can include up to 10 files.", "questions", ErrorType.Validation) with
    {
        Metadata = new Dictionary<string, object?> { ["limit"] = FormFileLimits.MaxFilesPerResponse, ["length"] = count },
    };

    public const string QuestionInvalidCode = "Forms.Draft.QuestionInvalid";
    public static Error QuestionInvalid(int index) =>
        Field(QuestionInvalidCode, "Check this question.", $"questions.{index}", ErrorType.Validation);

    public const string ConditionInvalidCode = "Forms.Draft.ConditionInvalid";
    public static Error ConditionInvalid(int index, int conditionIndex) =>
        Field(ConditionInvalidCode, "Check this condition.", $"questions.{index}.visibleIf.{conditionIndex}", ErrorType.Validation);

    public const string FormulaInvalidCode = "Forms.Draft.FormulaInvalid";
    public static Error FormulaInvalid(int index) =>
        Field(FormulaInvalidCode, "Check the formula and the data it uses.", $"questions.{index}.calculation", ErrorType.Validation);

    public const string RowsInvalidCode = "Forms.Draft.RowsInvalid";
    public static Error RowsInvalid(int index) =>
        Field(RowsInvalidCode, "Check the block limits and its questions.", $"questions.{index}.rows", ErrorType.Validation);

    public const string RowsEmptyCode = "Forms.Draft.RowsEmpty";
    public static Error RowsEmpty(int index) =>
        Field(RowsEmptyCode, "Add at least one question to the block.", $"questions.{index}", ErrorType.Validation);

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

    public const string RecipientFilterInvalidCode = "Forms.Draft.RecipientFilterInvalid";
    /// <summary>
    /// Un filtro de la pregunta que no sirve (E16): un campo que no tiene el papel «Filtro», repetido o quitado; un valor fijo fuera
    /// de su fuente; un dato con otra fuente, o una pregunta que no es de un catálogo a mano.
    /// </summary>
    public static Error RecipientFilterInvalid(int index, int filterIndex) =>
        RecipientFilterFieldInvalid($"questions.{index}.recipientFilters.{filterIndex}");
    /// <summary>Lo mismo en los filtros sin guardar de la vista previa y del máximo de un catálogo, en <c>filters.{j}</c>.</summary>
    public static Error RecipientFilterInvalid(int filterIndex) => RecipientFilterFieldInvalid($"filters.{filterIndex}");

    public const string RecipientFilterForCustomersCode = "Forms.Draft.RecipientFilterForCustomers";
    /// <summary>Un filtro según quien lo recibe en un formulario solo para clientes (E16).</summary>
    public static Error RecipientFilterForCustomers(int index) =>
        Field(RecipientFilterForCustomersCode, "A customers-only form can't filter by recipient.", $"questions.{index}", ErrorType.Validation);

    public const string DependentListInvalidCode = "Forms.Draft.DependentListInvalid";
    public static Error DependentListInvalid(int index, int filterIndex) =>
        Field(DependentListInvalidCode, "Choose an earlier single-choice question from the source catalog.",
            $"questions.{index}.recipientFilters.{filterIndex}", ErrorType.Validation);

    public const string DependentListForCustomersCode = "Forms.Draft.DependentListForCustomers";
    public static Error DependentListForCustomers(int index) =>
        Field(DependentListForCustomersCode, "A customers-only form can't use a dependent list.", $"questions.{index}", ErrorType.Validation);

    private static ValidationError RecipientFilterFieldInvalid(string field) =>
        Field(RecipientFilterInvalidCode, "Check this filter: its field, value or data item no longer works.", field, ErrorType.Validation);

    private static ValidationError Field(string code, string description, string field, ErrorType type) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, type);
}
