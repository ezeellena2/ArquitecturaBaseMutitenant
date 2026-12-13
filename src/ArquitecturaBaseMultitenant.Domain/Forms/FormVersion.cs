using System.Text.Json;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Domain.Forms;

/// <summary>
/// Una versión inmutable y sellada de un formulario al aceptar su publicación (E14, §3 y §4). Sin títulos de sección,
/// <see cref="TitlesJson"/> queda en <c>null</c> para conservar los mismos bytes canónicos que el borrador (T24).
/// </summary>
public sealed class FormVersion : Entity, ITenantOwned
{
    private FormVersion() { }

    public Guid TenantId { get; private set; }
    public Guid DefinitionId { get; private set; }
    public int Number { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public FormAudience Audience { get; private set; }
    public bool AppOnly { get; private set; }
    public bool PublishedWithoutNumber { get; private set; }
    public string QuestionsJson { get; private set; } = "[]";
    public string? TitlesJson { get; private set; }
    public string? ReadingJson { get; private set; }
    public string SubmitLabel { get; private set; } = string.Empty;
    public string ContentHash { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public Guid CreatedByUserId { get; private set; }
    public int? MaxFileBytes { get; private set; }

    public static Result<FormVersion> Seal(FormDefinition definition, int number, Guid createdByUserId, DateTime createdAtUtc,
        int? maxFileBytes = null, bool publishWithoutNumber = false)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        if (createdByUserId == Guid.Empty) throw new ArgumentException("A creator user id is required.", nameof(createdByUserId));
        if (createdAtUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC timestamp required.", nameof(createdAtUtc));

        var draft = definition.ReadDraft();
        var completeness = CheckCompleteness(definition.Name, draft);
        if (completeness.IsFailure) return completeness.Error;
        var logicIssues = FormDraftLogic.FindPublicationIssues(draft.Questions);
        if (logicIssues.Count > 0) return logicIssues[0].Error;

        var questionsJson = draft.QuestionsToJson();
        var titlesJson = draft.Titles.Count == 0 ? null : JsonSerializer.Serialize(draft.Titles, FormDraft.JsonOptions);

        return new FormVersion
        {
            DefinitionId = definition.Id,
            Number = number,
            Name = definition.Name,
            Audience = draft.Audience,
            AppOnly = draft.AppOnly || publishWithoutNumber,
            PublishedWithoutNumber = publishWithoutNumber && !draft.AppOnly,
            QuestionsJson = questionsJson,
            TitlesJson = titlesJson,
            ReadingJson = draft.Reading?.ToJson(),
            SubmitLabel = draft.SubmitLabel,
            ContentHash = draft.ComputeContentHash(definition.Name),
            CreatedAtUtc = createdAtUtc,
            CreatedByUserId = createdByUserId,
            MaxFileBytes = maxFileBytes,
        };
    }

    /// <summary>
    /// Comprueba que el borrador tenga todos los textos obligatorios y que cada título tenga texto y al menos una pregunta debajo
    /// (E14, §4 y T24).
    /// </summary>
    public static Result CheckCompleteness(string name, FormDraft draft)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(draft);

        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Add(string field) => errors[field] = [FormPublicationErrors.IncompleteCode];

        if (string.IsNullOrWhiteSpace(name)) Add("name");
        if (string.IsNullOrWhiteSpace(draft.SubmitLabel)) Add("submitLabel");
        if (draft.Questions.Count == 0) Add("questions");

        for (var i = 0; i < draft.Questions.Count; i++)
        {
            var question = draft.Questions[i];
            if (string.IsNullOrWhiteSpace(question.Label)) Add($"questions.{i}.label");
            if (question.Type is FormQuestionType.Choice or FormQuestionType.MultiChoice && question.CatalogId is null)
            {
                if (question.Options.Count == 0) Add($"questions.{i}.options");
                for (var j = 0; j < question.Options.Count; j++)
                {
                    if (string.IsNullOrWhiteSpace(question.Options[j].Label))
                        Add($"questions.{i}.options.{j}.label");
                }
            }
        }

        var titlePositions = draft.Questions.Count(question => question.RowsOf is null);
        for (var i = 0; i < draft.Titles.Count; i++)
        {
            var title = draft.Titles[i];
            if (string.IsNullOrWhiteSpace(title.Text)) Add($"titles.{i}.text");
            var nextStartsBeforeSameOrEarlierQuestion = i + 1 < draft.Titles.Count && draft.Titles[i + 1].Start <= title.Start;
            if (title.Start < 0 || title.Start >= titlePositions || nextStartsBeforeSameOrEarlierQuestion)
                Add($"titles.{i}.start");
        }

        return errors.Count == 0 ? Result.Success() : FormPublicationErrors.Incomplete(errors);
    }

    public IReadOnlyList<FormDraftQuestion> ReadQuestions() => FormDraft.QuestionsFromJson(QuestionsJson);

    public IReadOnlyList<FormDraftTitle> ReadTitles() => FormDraft.TitlesFromJson(TitlesJson);
    public FormReading? ReadReading() => FormReading.Read(ReadingJson);

    public int ReadMaxFileBytes() => MaxFileBytes ?? FormFileLimits.DefaultFileMiB * FormFileLimits.BytesPerMiB;
}
