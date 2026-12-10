using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>
/// Resultado de comprobar un borrador antes de publicar (E14, §6.3, §6.4 y §6b.1): los problemas, que frenan, y los avisos de los filtros
/// por destinatario (E16), que no.
/// </summary>
internal sealed record FormDraftPublicationCheck(
    string ContentHash,
    IReadOnlyList<FormPublicationIssueResponse> Issues,
    IReadOnlyList<FormPublicationChangeResponse> Changes,
    Error? Failure,
    IReadOnlyList<FormPublicationWarningResponse> Warnings,
    int? ComponentCount = null);

/// <summary>
/// Decide sin escribir si un borrador se puede publicar: arma el <c>ContentHash</c> canónico, lo comprueba contra completitud, catálogos
/// a mano (T22 y T23), sus filtros por destinatario con sus avisos (E16, B10) y límites puros del canal estructurado, calcula los
/// cambios frente a la versión activa y confirma que quien publicó conserva <c>forms.publish</c> antes de tocar el canal (E14, §6.3,
/// §6.4 y B5).
/// </summary>
internal sealed class FormPublicationPolicy(
    IFormCatalogReader catalogReader,
    FormCatalogFiltersPolicy filtersPolicy,
    FormCatalogPresentationBuilder presentations,
    FormCatalogFieldValuePolicy values,
    FormPublicationFiltersPolicy recipientFilters,
    FormFilePublicationPolicy files,
    IPermissionService permissions,
    FormLogicPolicy logic)
{
    public static string ComputeContentHash(string name, FormDraft draft)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(draft);
        return draft.ComputeContentHash(name);
    }

    public static IReadOnlyList<FormPublicationChangeResponse> BuildChanges(FormDraft draft,
        IReadOnlyList<FormDraftQuestion>? activeQuestions)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (activeQuestions is null) return [];

        var activeById = activeQuestions.ToDictionary(question => question.FieldId);
        var draftIds = draft.Questions.Select(question => question.FieldId).ToHashSet();
        var moved = FindMovesToRows(draft.Questions, activeQuestions, activeById, draftIds);
        var replaced = moved.Values.ToHashSet();
        var changes = new List<FormPublicationChangeResponse>();

        foreach (var question in draft.Questions)
        {
            if (!activeById.TryGetValue(question.FieldId, out var previous))
            {
                var kind = moved.ContainsKey(question.FieldId) ? FormPublicationChangeKind.MovedToBlock : FormPublicationChangeKind.Added;
                changes.Add(new FormPublicationChangeResponse(kind, question.FieldId, question.Label));
            }
            else if (!QuestionsEqual(previous, question))
            {
                changes.Add(new FormPublicationChangeResponse(FormPublicationChangeKind.Changed, question.FieldId, question.Label));
            }
        }

        foreach (var previous in activeQuestions)
        {
            if (!draftIds.Contains(previous.FieldId) && !replaced.Contains(previous.FieldId))
            {
                changes.Add(new FormPublicationChangeResponse(FormPublicationChangeKind.Removed, previous.FieldId, previous.Label));
            }
        }

        return changes.Count <= FormLimits.MaxPublicationChanges
            ? changes
            : [.. changes.Take(FormLimits.MaxPublicationChanges)];
    }

    private static Dictionary<Guid, Guid> FindMovesToRows(IReadOnlyList<FormDraftQuestion> draftQuestions,
        IReadOnlyList<FormDraftQuestion> activeQuestions, Dictionary<Guid, FormDraftQuestion> activeById, HashSet<Guid> draftIds)
    {
        var removed = activeQuestions.Where(question => question.RowsOf is null && question.Type != FormQuestionType.Rows
            && !draftIds.Contains(question.FieldId)).ToList();
        var moves = new Dictionary<Guid, Guid>();
        foreach (var added in draftQuestions.Where(question => question.RowsOf is not null && !activeById.ContainsKey(question.FieldId)))
        {
            var previous = removed.FirstOrDefault(question => question.CatalogId == added.CatalogId
                && (question.Type == added.Type || question.Type == FormQuestionType.MultiChoice && added.Type == FormQuestionType.Choice)
                && string.Equals(question.Label, added.Label, StringComparison.OrdinalIgnoreCase));
            if (previous is null) continue;
            removed.Remove(previous);
            moves.Add(added.FieldId, previous.FieldId);
        }

        return moves;
    }

    public async Task<FormDraftPublicationCheck> CheckDraftAsync(Guid definitionId, string name, string prefix, FormDraft draft,
        int nextVersionNumber, IReadOnlyList<FormDraftQuestion>? activeQuestions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(draft);

        var contentHash = ComputeContentHash(name, draft);
        if (files.CheckAttachments(draft) is { } fileError)
            return new FormDraftPublicationCheck(contentHash, [], [], fileError, []);
        var scope = new DraftCheckScope(draft.Audience);
        var issues = scope.Issues;
        Error? failure = null;

        var completeness = FormVersion.CheckCompleteness(name, draft);
        if (completeness.IsFailure)
        {
            failure = completeness.Error;
            AppendCompletenessIssues(name, draft, issues);
        }

        var logicError = AppendLogicIssues(draft, FormDraftLogic.FindPublicationIssues(draft.Questions), issues);
        failure ??= logicError;
        var externalLogicError = AppendLogicIssues(draft, await logic.FindCatalogPublicationIssuesAsync(draft, ct), issues);
        failure ??= externalLogicError;

        var catalogError = await CheckCatalogQuestionsAsync(draft, scope, ct);
        failure ??= catalogError;

        var structured = FormStructuredVersionBuilder.ToStructuredVersion(definitionId, Guid.Empty,
            Math.Max(1, nextVersionNumber), prefix, name, draft, contentHash);
        var channelCheck = files.CheckChannel(structured);
        var channelError = AppendChannelIssues(channelCheck, issues);
        failure ??= channelError;
        if (channelCheck.RowsWarning is { } rowsWarning)
            scope.Warnings.Add(new FormPublicationWarningResponse(rowsWarning.FieldId, FormPublicationWarningCode.RowsOverLimit,
                rowsWarning.Max, null, rowsWarning.Limit, null, null));

        // B6 levanta esta guarda cuando la captura interpreta la visibilidad, los ítems y los cálculos de la versión sellada.
        if (failure is null && draft.Questions.FirstOrDefault(RequiresLogicChannel) is { } logicQuestion)
        {
            var issue = new FormPublicationIssueResponse(logicQuestion.FieldId, null, null, "channel",
                FormPublicationErrors.ChannelIssuesCode, null, null);
            issues.Add(issue);
            failure = FormPublicationErrors.ChannelIssues(new[] { issue });
        }

        var cappedIssues = issues.Count <= FormLimits.MaxPublicationIssues
            ? issues
            : [.. issues.Take(FormLimits.MaxPublicationIssues)];
        var changes = BuildChanges(draft, activeQuestions);
        var warnings = scope.Warnings.Count <= FormRecipientFilterLimits.MaxPublicationWarnings
            ? scope.Warnings
            : [.. scope.Warnings.Take(FormRecipientFilterLimits.MaxPublicationWarnings)];
        return new FormDraftPublicationCheck(contentHash, cappedIssues, changes, failure, warnings, channelCheck.ComponentCount);
    }

    /// <summary>Quien pidió publicar sigue con <c>forms.publish</c>: si lo perdió antes de tocar el canal, la publicación no sale (§6.4).</summary>
    public Task<bool> CanStillPublishAsync(Guid? actorId, CancellationToken ct) => actorId is { } id
        ? permissions.HasPermissionAsync(id, Permissions.Forms.Publish, ct)
        : Task.FromResult(false);

    private static bool RequiresLogicChannel(FormDraftQuestion question) =>
        question.Type is FormQuestionType.Calculation or FormQuestionType.Rows || question.VisibleIf is { Count: > 0 };

    private static Error? AppendLogicIssues(FormDraft draft, IReadOnlyList<FormDraftLogicIssue> source,
        List<FormPublicationIssueResponse> issues)
    {
        foreach (var issue in source)
        {
            var path = issue.Error is ValidationError validation ? validation.Errors.Keys.First() : $"questions.{issue.QuestionIndex}";
            issues.Add(new FormPublicationIssueResponse(draft.Questions[issue.QuestionIndex].FieldId, null, null,
                path, issue.Error.Code, null, null));
        }

        return source.Count > 0 ? source[0].Error : null;
    }

    private static Error? AppendChannelIssues(StructuredFormCheck channelCheck, List<FormPublicationIssueResponse> issues)
    {
        if (channelCheck.IsValid) return null;
        var mappedChannelIssues = channelCheck.Issues.Take(FormLimits.MaxPublicationIssues)
            .Select(FormStructuredVersionBuilder.ToIssueResponse).ToArray();
        issues.AddRange(mappedChannelIssues);
        return FormPublicationErrors.ChannelIssues(mappedChannelIssues);
    }

    private async Task<Error?> CheckCatalogQuestionsAsync(FormDraft draft, DraftCheckScope scope, CancellationToken ct)
    {
        Guid[] catalogIds = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        if (catalogIds.Length == 0) return null;

        var catalogsById = new Dictionary<Guid, FormCatalogStoredRow>(catalogIds.Length);
        foreach (var catalogId in catalogIds)
        {
            if (await catalogReader.FindAsync(catalogId, ct) is { } found) catalogsById[catalogId] = found;
        }

        var states = await filtersPolicy.DecideStatesAsync([.. catalogsById.Values], ct);
        Error? firstError = null;

        for (var index = 0; index < draft.Questions.Count; index++)
        {
            var question = draft.Questions[index];
            if (question.CatalogId is not { } catalogId) continue;

            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                scope.Issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                    $"questions.{index}.catalogId", FormDraftErrors.CatalogUnavailableCode, null, null));
                firstError ??= FormDraftErrors.CatalogUnavailable(index);
                continue;
            }

            if (catalog.Source != FormCatalogSource.Manual)
            {
                // Solo un catálogo a mano tiene campos «Filtro»: uno filtrado de otro no se podría mandar (E16, B10).
                if (question.RecipientFilters is not { Count: > 0 }) continue;
                scope.Issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                    $"questions.{index}.recipientFilters.0", FormDraftErrors.RecipientFilterInvalidCode, null, null));
                firstError ??= FormDraftErrors.RecipientFilterInvalid(index, 0);
                continue;
            }

            var manualError = await CheckManualCatalogQuestionAsync(index, question, catalog, scope, ct);
            firstError ??= manualError;
        }

        return firstError;
    }

    private async Task<Error?> CheckManualCatalogQuestionAsync(int index, FormDraftQuestion question, FormCatalogStoredRow catalog,
        DraftCheckScope scope, CancellationToken ct)
    {
        var issues = scope.Issues;
        if (!scope.Presentations.TryGetValue(catalog.Id, out var storedPresentation))
        {
            storedPresentation = await catalogReader.FindPresentationAsync(catalog.Id, ct);
            scope.Presentations[catalog.Id] = storedPresentation;
        }

        if (storedPresentation is null)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogUnavailableCode, null, null));
            return FormDraftErrors.CatalogUnavailable(index);
        }

        var fields = FormCatalogField.ListFromJson(storedPresentation.FieldsJson);
        var ownPresentation = question.Presentation is null
            ? null
            : new StructuredOptionPresentation(question.Presentation.Title, question.Presentation.Description);
        if (!FormOfferBuilder.TryResolveLayout(ownPresentation, storedPresentation.Presentation, fields, catalog.ValueType, out var layout))
        {
            var code = ownPresentation is not null
                ? FormDraftErrors.QuestionInvalidCode
                : FormDraftErrors.CatalogPresentationInvalidCode;
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.presentation", code, null, null));
            return ownPresentation is not null
                ? FormDraftErrors.QuestionInvalid(index)
                : FormDraftErrors.CatalogPresentationInvalid(index);
        }

        var filtered = await recipientFilters.CheckAsync(index, question, scope.Audience, catalog, storedPresentation, scope.Reads, ct);
        scope.Warnings.AddRange(filtered.Warnings);
        if (filtered.Issue is not null)
        {
            issues.Add(filtered.Issue);
            return filtered.Error;
        }

        var maxOptions = question.Type == FormQuestionType.MultiChoice
            ? FormLimits.MaxMultiChoiceOptions
            : FormLimits.MaxCatalogChoiceOptions;
        if (!filtered.IsFiltered && catalog.ActiveItems > maxOptions)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogTooLargeCode, maxOptions, catalog.ActiveItems));
            return FormDraftErrors.CatalogTooLarge(index);
        }

        // Con un filtro según quien lo recibe, el catálogo puede pasar el tope: la presentación se comprueba en sus primeras opciones.
        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var take = filtered.ByRecipient ? maxOptions : maxOptions + 1;
        var batch = filtered.Match is null
            ? await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take, ct)
            : await catalogReader.ListMatchingActiveItemBatchAsync(catalog.Id, fieldKeys, filtered.Match, take, ct);
        if (batch.Count > maxOptions)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null, $"questions.{index}.catalogId",
                FormDraftErrors.CatalogTooLargeCode, maxOptions, filtered.IsFiltered ? batch.Count : Math.Max(catalog.ActiveItems, batch.Count)));
            return FormDraftErrors.CatalogTooLarge(index);
        }

        if (batch.Count == 0) return null;

        scope.Culture ??= await values.CultureAsync(ct);
        var built = await presentations.BuildAsync(layout, batch, scope.Culture, ct);
        if (built.Any(item => item.Issue is not null))
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.presentation", FormDraftErrors.CatalogPresentationInvalidCode, null, null));
            return FormDraftErrors.CatalogPresentationInvalid(index);
        }

        return null;
    }

    private static void AppendCompletenessIssues(string name, FormDraft draft, List<FormPublicationIssueResponse> issues)
    {
        if (string.IsNullOrWhiteSpace(name))
            issues.Add(new FormPublicationIssueResponse(null, null, null, "name", FormPublicationErrors.IncompleteCode, null, null));
        if (string.IsNullOrWhiteSpace(draft.SubmitLabel))
            issues.Add(new FormPublicationIssueResponse(null, null, null, "submitLabel", FormPublicationErrors.IncompleteCode, null, null));
        if (draft.Questions.Count == 0)
            issues.Add(new FormPublicationIssueResponse(null, null, null, "questions", FormPublicationErrors.IncompleteCode, null, null));

        for (var i = 0; i < draft.Questions.Count; i++)
        {
            var question = draft.Questions[i];
            if (string.IsNullOrWhiteSpace(question.Label))
                issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null, $"questions.{i}.label", FormPublicationErrors.IncompleteCode, null, null));

            if (question.Type is not (FormQuestionType.Choice or FormQuestionType.MultiChoice) || question.CatalogId is not null)
                continue;

            if (question.Options.Count == 0)
                issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null, $"questions.{i}.options", FormPublicationErrors.IncompleteCode, null, null));

            for (var j = 0; j < question.Options.Count; j++)
            {
                if (string.IsNullOrWhiteSpace(question.Options[j].Label))
                {
                    issues.Add(new FormPublicationIssueResponse(question.FieldId, null, question.Options[j].ChoiceId,
                        $"questions.{i}.options.{j}.label", FormPublicationErrors.IncompleteCode, null, null));
                }
            }
        }

        var titlePositions = draft.Questions.Count(question => question.RowsOf is null);
        for (var i = 0; i < draft.Titles.Count; i++)
        {
            var title = draft.Titles[i];
            if (string.IsNullOrWhiteSpace(title.Text))
                issues.Add(new FormPublicationIssueResponse(null, title.TitleId, null, $"titles.{i}.text", FormPublicationErrors.IncompleteCode, null, null));

            var nextStartsBeforeSameOrEarlier = i + 1 < draft.Titles.Count && draft.Titles[i + 1].Start <= title.Start;
            if (title.Start < 0 || title.Start >= titlePositions || nextStartsBeforeSameOrEarlier)
                issues.Add(new FormPublicationIssueResponse(null, title.TitleId, null, $"titles.{i}.start", FormPublicationErrors.IncompleteCode, null, null));
        }
    }

    private static readonly JsonSerializerOptions ComparisonJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Lo que junta una comprobación: los problemas, los avisos y lo que se lee una vez por borrador.</summary>
    private sealed class DraftCheckScope(FormAudience audience)
    {
        public FormAudience Audience { get; } = audience;
        public List<FormPublicationIssueResponse> Issues { get; } = [];
        public List<FormPublicationWarningResponse> Warnings { get; } = [];
        public Dictionary<Guid, FormCatalogPresentationRow?> Presentations { get; } = [];
        public FormOfferFilterReads Reads { get; } = new();
        public DisplayFormatContext? Culture { get; set; }
    }

    private static bool QuestionsEqual(FormDraftQuestion left, FormDraftQuestion right) =>
        string.Equals(
            JsonSerializer.Serialize(left, ComparisonJsonOptions),
            JsonSerializer.Serialize(right, ComparisonJsonOptions),
            StringComparison.Ordinal);
}
