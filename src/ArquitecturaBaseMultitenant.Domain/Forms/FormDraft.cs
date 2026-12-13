using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// El borrador guardado en <see cref="FormDefinition.Draft"/> como jsonb (<c>format: 1</c>, E14, §3 y §4). Cada texto es uno solo
/// (decisión 35); sin títulos de sección, la propiedad <c>titles</c> se omite para que el borrador y la versión sellada salgan con
/// los mismos bytes (T24).
/// </summary>
public sealed record FormDraft(int Format, FormAudience Audience, string SubmitLabel,
    IReadOnlyList<FormDraftQuestion> Questions, IReadOnlyList<FormDraftTitle> Titles, bool AppOnly = false)
{
    public const int CurrentFormat = 1;
    public const int MaxQuestions = 40;
    public const int MaxTitles = 40;
    public const int MaxChoiceOptions = 50;
    public const int MaxMultiChoiceOptions = 20;
    public const int MaxNumberDecimals = 6;
    public const int MaxPresentationPlaces = 4 + FormCatalogField.MaxActive;
    /// <summary>Filtros por destinatario de una pregunta: uno por campo con papel «Filtro» (E16).</summary>
    public const int MaxRecipientFilters = FormCatalogField.MaxActive;

    /// <summary>Catálogo de la plantilla a catálogo original de la copia. No forma parte de una publicación del formulario.</summary>
    public IReadOnlyDictionary<Guid, Guid>? SourceTemplateCatalogs { get; init; }
    public FormReading? Reading { get; init; }

    internal static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public static FormDraft Empty(FormAudience audience = FormAudience.Employees, string submitLabel = "") =>
        new(CurrentFormat, audience, submitLabel, [], []);

    public string ToJson() => JsonSerializer.Serialize(
        new StoredDraft(Format, Audience, SubmitLabel, Questions, Titles.Count == 0 ? null : Titles, AppOnly, SourceTemplateCatalogs, Reading), JsonOptions);

    public static FormDraft FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var stored = JsonSerializer.Deserialize<StoredDraft>(json, JsonOptions)
            ?? throw new InvalidOperationException("The form draft JSON is empty.");
        return new FormDraft(stored.Format <= 0 ? CurrentFormat : stored.Format, stored.Audience,
            stored.SubmitLabel ?? string.Empty, stored.Questions ?? [], stored.Titles ?? [], stored.AppOnly)
        {
            SourceTemplateCatalogs = stored.SourceTemplateCatalogs,
            Reading = stored.Reading,
        };
    }

    public string QuestionsToJson() => JsonSerializer.Serialize(Questions, JsonOptions);

    public static IReadOnlyList<FormDraftQuestion> QuestionsFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<List<FormDraftQuestion>>(json, JsonOptions) ?? [];
    }

    public static IReadOnlyList<FormDraftTitle> TitlesFromJson(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? []
            : JsonSerializer.Deserialize<List<FormDraftTitle>>(json, JsonOptions) ?? [];

    /// <summary>SHA-256 en minúsculas del JSON canónico del contenido publicable (formato versionado y orden fijo, §3).</summary>
    public string ComputeContentHash(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var canonical = JsonSerializer.Serialize(
            new CanonicalVersionContent(CurrentFormat, name.Trim(), Audience, SubmitLabel, Questions,
                Titles.Count == 0 ? null : Titles, AppOnly, Reading),
            JsonOptions);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexStringLower(digest);
    }

    /// <summary>Valida un paquete de biblioteca con las identidades locales que van a conservar sus copias.</summary>
    public static Result<FormDraft> FromTemplateInputs(FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles) =>
        Build(null, audience, submitLabel, questions, titles, null, useLocalIdentities: true);

    internal static Result<FormDraft> Build(FormDraft? current, FormAudience audience, string? submitLabel,
        IReadOnlyList<FormDraftQuestionInput> questions, IReadOnlyList<FormDraftTitleInput> titles,
        IReadOnlySet<Guid>? publishedFieldIds, bool appOnly = false, bool useLocalIdentities = false)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentNullException.ThrowIfNull(titles);
        if (!Enum.IsDefined(audience)) throw new ArgumentOutOfRangeException(nameof(audience));
        if (appOnly && audience == FormAudience.Customers) return FormDraftErrors.AppOnlyForCustomers;

        var cleanSubmitLabel = (submitLabel ?? string.Empty).Trim();
        if (cleanSubmitLabel.Length > FormsTextLimits.SubmitLabel)
            throw new ArgumentException("The submit label exceeds its maximum length.", nameof(submitLabel));

        if (questions.Count(question => question?.Type != FormQuestionType.Rows) > MaxQuestions)
            return FormDraftErrors.TooManyQuestions;
        // Deja pasar hasta un bloque adicional para que su segundo caso conserve el error de ubicación.
        if (questions.Count > MaxQuestions + 1)
            return FormDraftErrors.RowsInvalid(MaxQuestions + 1);
        if (titles.Count > MaxTitles)
            return InvalidField("Validation.Failed", "Too many section titles.", "titles");

        var previousQuestions = current?.Questions.ToDictionary(question => question.FieldId) ?? [];
        var previousTitles = current?.Titles.ToDictionary(title => title.TitleId) ?? [];
        var seenFieldIds = new HashSet<Guid>();
        var builtQuestions = new List<FormDraftQuestion>(questions.Count);

        for (var index = 0; index < questions.Count; index++)
        {
            var input = questions[index];
            if (input is null || useLocalIdentities && input.FieldId is null) return FormDraftErrors.QuestionInvalid(index);
            FormDraftQuestion? previous = null;
            if (input.FieldId is { } existingId)
            {
                if (existingId == Guid.Empty || !seenFieldIds.Add(existingId)
                    || !useLocalIdentities && !previousQuestions.TryGetValue(existingId, out previous))
                    return FormDraftErrors.QuestionInvalid(index);
            }

            var builtQuestion = BuildQuestion(index, input, previous, publishedFieldIds, useLocalIdentities);
            if (builtQuestion.IsFailure) return builtQuestion.Error;
            builtQuestions.Add(builtQuestion.Value);
        }

        var resolvedLogic = FormDraftLogic.Resolve(questions, builtQuestions, previousQuestions, publishedFieldIds);
        if (resolvedLogic is not null) return resolvedLogic;
        var titlePositions = builtQuestions.Count(question => question.RowsOf is null);

        var seenTitleIds = new HashSet<Guid>();
        var builtTitles = new List<FormDraftTitle>(titles.Count);
        var minStart = 0;
        for (var index = 0; index < titles.Count; index++)
        {
            var input = titles[index];
            if (input is null || useLocalIdentities && input.TitleId is null)
                return InvalidField("Validation.Failed", "Invalid section title.", $"titles.{index}");
            if (input.TitleId is { } existingTitleId)
            {
                if (existingTitleId == Guid.Empty || !seenTitleIds.Add(existingTitleId)
                    || !useLocalIdentities && !previousTitles.ContainsKey(existingTitleId))
                    return InvalidField("Validation.Failed", "Invalid section title identity.", $"titles.{index}");
            }

            var text = (input.Text ?? string.Empty).Trim();
            if (text.Length > FormsTextLimits.SectionTitle || input.Start < minStart || input.Start > titlePositions)
                return InvalidField("Validation.Failed", "Invalid section title.", $"titles.{index}");

            minStart = input.Start;
            builtTitles.Add(new FormDraftTitle(input.TitleId ?? Guid.CreateVersion7(), text, input.Start));
        }

        return new FormDraft(CurrentFormat, audience, cleanSubmitLabel, builtQuestions, builtTitles, appOnly)
        {
            SourceTemplateCatalogs = current?.SourceTemplateCatalogs,
            Reading = current?.Reading,
        };
    }

    private static Result<FormDraftQuestion> BuildQuestion(int index, FormDraftQuestionInput input,
        FormDraftQuestion? previous, IReadOnlySet<Guid>? publishedFieldIds, bool useLocalIdentities)
    {
        if (!Enum.IsDefined(input.Type) || !ValidateFileBounds(input))
            return FormDraftErrors.QuestionInvalid(index);

        var label = (input.Label ?? string.Empty).Trim();
        var help = string.IsNullOrWhiteSpace(input.Help) ? null : input.Help.Trim();
        if (label.Length > FormsTextLimits.QuestionLabel || help?.Length > FormsTextLimits.QuestionHelp)
            return FormDraftErrors.QuestionInvalid(index);

        var constraints = ValidateQuestionConstraints(index, input);
        if (constraints.IsFailure) return constraints.Error;
        var (decimals, minSelections, maxSelections, presentation) = constraints.Value;

        var reemitIdentity = ShouldReemitFieldIdentity(input, previous, publishedFieldIds);
        var fieldId = useLocalIdentities ? input.FieldId!.Value : reemitIdentity ? Guid.CreateVersion7() : previous!.FieldId;

        var builtOptions = BuildOptions(index, input.Options ?? [], previous, reemitIdentity, useLocalIdentities);
        if (builtOptions.IsFailure) return builtOptions.Error;

        if (CheckRecipientFilters(index, input) is { } invalidFilter) return invalidFilter;
        IReadOnlyList<FormRecipientFilter>? recipientFilters = input.RecipientFilters is { Count: > 0 } filters ? [.. filters] : null;

        return new FormDraftQuestion(fieldId, input.Type, label, help, IsRequired(input),
            input.MaxLength, decimals, minSelections, maxSelections, input.CatalogId, presentation, builtOptions.Value,
            recipientFilters, input.PhotoSource, input.MinFiles, input.MaxFiles,
            input.VisibleIf is { Count: > 0 } conditions ? [.. conditions] : null, input.Calculation, input.Rows, input.RowsOf);
    }

    private static bool IsRequired(FormDraftQuestionInput input) =>
        input.Rows is { } rows ? rows.MinRows > 0 : input.MinFiles is { } min ? min > 0 : input.Required;

    private static bool ValidateFileBounds(FormDraftQuestionInput input)
    {
        if (input.Type is not (FormQuestionType.Photo or FormQuestionType.Document))
            return input.PhotoSource is null && input.MinFiles is null && input.MaxFiles is null;
        if (input.MinFiles is not { } min || input.MaxFiles is not { } max || min < 0 || min > max
            || max is < 1 or > FormFileLimits.MaxFilesPerResponse)
            return false;
        return input.Type == FormQuestionType.Photo
            ? input.PhotoSource is { } source && Enum.IsDefined(source)
            : input.PhotoSource is null;
    }

    /// <summary>
    /// Los filtros por destinatario ya decididos contra el catálogo y los datos (E16): solo en una pregunta de elegir de un catálogo,
    /// hasta uno por campo. Sin filtros no se escribe la propiedad, así el borrador y el hash de antes de la E16 no cambian.
    /// </summary>
    private static Error? CheckRecipientFilters(int index, FormDraftQuestionInput input)
    {
        if (input.RecipientFilters is not { Count: > 0 } filters) return null;
        if (input.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice) || input.CatalogId is null)
            return FormDraftErrors.RecipientFilterInvalid(index, 0);

        var fields = new HashSet<Guid>();
        for (var filterIndex = 0; filterIndex < filters.Count; filterIndex++)
        {
            if (filterIndex >= MaxRecipientFilters || filters[filterIndex] is not { } filter || !fields.Add(filter.FieldId))
                return FormDraftErrors.RecipientFilterInvalid(index, filterIndex);
        }

        return null;
    }

    private static bool ShouldReemitFieldIdentity(FormDraftQuestionInput input, FormDraftQuestion? previous,
        IReadOnlySet<Guid>? publishedFieldIds) =>
        previous is null
        || previous.Type != input.Type
        || previous.RowsOf != input.RowsOf
        || previous.Calculation?.Currency != input.Calculation?.Currency
        || (previous.CatalogId != input.CatalogId && publishedFieldIds?.Contains(previous.FieldId) == true);

    private static Result<(int? Decimals, int? MinSelections, int? MaxSelections, FormCatalogPresentation? Presentation)>
        ValidateQuestionConstraints(int index, FormDraftQuestionInput input)
    {
        var options = input.Options ?? [];
        var isChoiceType = input.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice;
        if (!isChoiceType && (input.CatalogId is not null || input.Presentation is not null || options.Count > 0))
            return FormDraftErrors.QuestionInvalid(index);

        if (!ValidateTextAndNumberBounds(input, out var decimals))
            return FormDraftErrors.QuestionInvalid(index);

        if (!ValidateMultiChoiceBounds(input, out var minSelections, out var maxSelections))
            return FormDraftErrors.QuestionInvalid(index);

        if (!ValidateCatalogAndPresentation(input, options.Count, out var presentation))
            return FormDraftErrors.QuestionInvalid(index);

        var maxOwnOptions = input.Type == FormQuestionType.MultiChoice ? MaxMultiChoiceOptions : MaxChoiceOptions;
        if (isChoiceType && input.CatalogId is null && options.Count > maxOwnOptions)
            return FormDraftErrors.TooManyOptions(index);

        return (decimals, minSelections, maxSelections, presentation);
    }

    private static bool ValidateTextAndNumberBounds(FormDraftQuestionInput input, out int? decimals)
    {
        decimals = null;
        var isText = input.Type is FormQuestionType.ShortText or FormQuestionType.LongText;
        if (!isText && input.MaxLength is not null) return false;
        if (input.MaxLength is < 1 or > FormsTextLimits.RecordTextValue) return false;

        if (input.Type != FormQuestionType.Number) return input.Decimals is null;
        var requested = input.Decimals ?? 0;
        if (requested is < 0 or > MaxNumberDecimals) return false;
        decimals = requested;
        return true;
    }

    private static bool ValidateMultiChoiceBounds(FormDraftQuestionInput input, out int? minSelections, out int? maxSelections)
    {
        minSelections = null;
        maxSelections = null;
        if (input.Type != FormQuestionType.MultiChoice)
            return input.MinSelections is null && input.MaxSelections is null;

        if (input.MinSelections is not { } min || input.MaxSelections is not { } max) return false;
        if (min < 0 || max < 1 || min > max || max > MaxMultiChoiceOptions) return false;
        if (input.Required != (min > 0)) return false;

        minSelections = min;
        maxSelections = max;
        return true;
    }

    private static bool ValidateCatalogAndPresentation(FormDraftQuestionInput input, int optionCount,
        out FormCatalogPresentation? presentation)
    {
        presentation = null;
        if (input.CatalogId is not { } catalogId) return input.Presentation is null;
        if (catalogId == Guid.Empty || optionCount > 0) return false;
        if (input.Presentation is null) return true;

        presentation = NormalizePresentation(input.Presentation);
        return presentation is not null;
    }

    private static Result<IReadOnlyList<FormDraftChoice>> BuildOptions(int index, IReadOnlyList<FormDraftChoiceInput> options,
        FormDraftQuestion? previous, bool reemitIdentity, bool useLocalIdentities)
    {
        var previousOptions = previous?.Options.ToDictionary(option => option.ChoiceId) ?? [];
        var seenChoiceIds = new HashSet<Guid>();
        var built = new List<FormDraftChoice>(options.Count);

        foreach (var option in options)
        {
            if (option is null || useLocalIdentities && option.ChoiceId is null) return FormDraftErrors.QuestionInvalid(index);
            if (option.ChoiceId is { } existingId
                && (existingId == Guid.Empty || !seenChoiceIds.Add(existingId)
                    || !useLocalIdentities && !previousOptions.ContainsKey(existingId)))
            {
                return FormDraftErrors.QuestionInvalid(index);
            }

            var label = (option.Label ?? string.Empty).Trim();
            if (label.Length > FormsTextLimits.ChoiceLabel) return FormDraftErrors.QuestionInvalid(index);

            var choiceId = reemitIdentity && !useLocalIdentities || option.ChoiceId is null ? Guid.CreateVersion7() : option.ChoiceId.Value;
            built.Add(new FormDraftChoice(choiceId, label));
        }

        return built;
    }

    private static FormCatalogPresentation? NormalizePresentation(FormCatalogPresentation input)
    {
        if (input.Title is null || input.Description is null
            || input.Title.Count is 0 or > MaxPresentationPlaces
            || input.Description.Count > MaxPresentationPlaces)
        {
            return null;
        }

        var title = NormalizePlaces(input.Title);
        var description = NormalizePlaces(input.Description);
        return title is null || description is null ? null : new FormCatalogPresentation(title, description);
    }

    private static List<string>? NormalizePlaces(IReadOnlyList<string> places)
    {
        var normalized = new List<string>(places.Count);
        foreach (var place in places)
        {
            var canonical = place switch
            {
                FormCatalogPresentation.Text or FormCatalogPresentation.Code
                    or FormCatalogPresentation.Value or FormCatalogPresentation.Detail => place,
                _ => FormCatalogPresentation.FieldIdOf(place) is { } fieldId ? FormCatalogPresentation.Field(fieldId) : null,
            };
            if (canonical is null || normalized.Contains(canonical, StringComparer.Ordinal)) return null;
            normalized.Add(canonical);
        }

        return normalized;
    }

    private static ValidationError InvalidField(string code, string description, string field) =>
        new(code, description, new Dictionary<string, string[]> { [field] = [code] }, ErrorType.Validation);

    private sealed record StoredDraft(int Format, FormAudience Audience, string SubmitLabel,
        IReadOnlyList<FormDraftQuestion> Questions, IReadOnlyList<FormDraftTitle>? Titles,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AppOnly,
        IReadOnlyDictionary<Guid, Guid>? SourceTemplateCatalogs, FormReading? Reading);

    private sealed record CanonicalVersionContent(int Format, string Name, FormAudience Audience, string SubmitLabel,
        IReadOnlyList<FormDraftQuestion> Questions, IReadOnlyList<FormDraftTitle>? Titles,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AppOnly, FormReading? Reading);
}

/// <summary>
/// Una pregunta guardada en el borrador o sellada en una versión (E14, §3). <see cref="RecipientFilters"/> son sus filtros por
/// destinatario (E16), en el jsonb como <c>recipientFilters</c>; <c>null</c> sin filtros, que no se escribe.
/// </summary>
public sealed record FormDraftQuestion(Guid FieldId, FormQuestionType Type, string Label, string? Help, bool Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentation? Presentation, IReadOnlyList<FormDraftChoice> Options,
    IReadOnlyList<FormRecipientFilter>? RecipientFilters = null, FormPhotoSource? PhotoSource = null,
    int? MinFiles = null, int? MaxFiles = null, IReadOnlyList<FormLogicCondition>? VisibleIf = null,
    FormCalculation? Calculation = null, FormRowsRange? Rows = null, Guid? RowsOf = null)
{
    [JsonIgnore]
    public Guid? DependsOnFieldId => RecipientFilters?.FirstOrDefault(filter => filter.Mode == FormRecipientFilterMode.Answer)?.SourceFieldId;
}

/// <summary>Una opción propia de una pregunta de selección (E14, §3).</summary>
public sealed record FormDraftChoice(Guid ChoiceId, string Label);

/// <summary>Un título de sección entre las preguntas: <see cref="Start"/> es cuántas preguntas van antes (E14, T24 y K1).</summary>
public sealed record FormDraftTitle(Guid TitleId, string Text, int Start);

/// <summary>
/// Entrada al dominio para armar o editar una pregunta del borrador; una nueva llega con <see cref="FieldId"/> en <c>null</c>.
/// <see cref="RecipientFilters"/> llegan ya decididos contra el catálogo y los datos de las personas (E16).
/// </summary>
public sealed record FormDraftQuestionInput(Guid? FieldId, FormQuestionType Type, string? Label, string? Help, bool Required,
    int? MaxLength, int? Decimals, int? MinSelections, int? MaxSelections, Guid? CatalogId,
    FormCatalogPresentation? Presentation, IReadOnlyList<FormDraftChoiceInput>? Options,
    IReadOnlyList<FormRecipientFilter>? RecipientFilters = null, FormPhotoSource? PhotoSource = null,
    int? MinFiles = null, int? MaxFiles = null, IReadOnlyList<FormLogicCondition>? VisibleIf = null,
    FormCalculation? Calculation = null, FormRowsRange? Rows = null, Guid? RowsOf = null, Guid? ClientFieldId = null);

/// <summary>Entrada al dominio para una opción propia; una nueva llega con <see cref="ChoiceId"/> en <c>null</c>.</summary>
public sealed record FormDraftChoiceInput(Guid? ChoiceId, string? Label, Guid? ClientChoiceId = null);

/// <summary>Entrada al dominio para un título de sección; uno nuevo llega con <see cref="TitleId"/> en <c>null</c>.</summary>
public sealed record FormDraftTitleInput(Guid? TitleId, string? Text, int Start);

/// <summary>Resultado de guardar el borrador: el borrador con las identidades emitidas y si hubo algún cambio real en la fila.</summary>
public sealed record FormDraftSaveResult(FormDraft Draft, bool Changed);
