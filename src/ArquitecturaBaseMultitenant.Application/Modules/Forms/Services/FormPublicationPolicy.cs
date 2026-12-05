using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Resultado de comprobar un borrador antes de publicar (E14, §6.3, §6.4 y §6b.1).</summary>
internal sealed record FormDraftPublicationCheck(
    string ContentHash,
    IReadOnlyList<FormPublicationIssueResponse> Issues,
    IReadOnlyList<FormPublicationChangeResponse> Changes,
    Error? Failure);

/// <summary>
/// Decide sin escribir si un borrador se puede publicar: arma el <c>ContentHash</c> canónico, lo comprueba contra completitud, catálogos
/// a mano (T22 y T23) y límites puros del canal estructurado, calcula los cambios frente a la versión activa y confirma que quien
/// publicó conserva <c>forms.publish</c> antes de tocar el canal (E14, §6.3, §6.4 y B5).
/// </summary>
internal sealed class FormPublicationPolicy(
    IFormCatalogReader catalogReader,
    FormCatalogFiltersPolicy filtersPolicy,
    FormCatalogPresentationBuilder presentations,
    FormCatalogFieldValuePolicy values,
    IStructuredFormChannel channel,
    IPermissionService permissions,
    ICurrentUser currentUser)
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
        var changes = new List<FormPublicationChangeResponse>();

        foreach (var question in draft.Questions)
        {
            if (!activeById.TryGetValue(question.FieldId, out var previous))
            {
                changes.Add(new FormPublicationChangeResponse(FormPublicationChangeKind.Added, question.FieldId, question.Label));
            }
            else if (!QuestionsEqual(previous, question))
            {
                changes.Add(new FormPublicationChangeResponse(FormPublicationChangeKind.Changed, question.FieldId, question.Label));
            }
        }

        foreach (var previous in activeQuestions)
        {
            if (!draftIds.Contains(previous.FieldId))
            {
                changes.Add(new FormPublicationChangeResponse(FormPublicationChangeKind.Removed, previous.FieldId, previous.Label));
            }
        }

        return changes.Count <= FormLimits.MaxPublicationChanges
            ? changes
            : [.. changes.Take(FormLimits.MaxPublicationChanges)];
    }

    public async Task<FormDraftPublicationCheck> CheckDraftAsync(Guid definitionId, string name, string prefix, FormDraft draft,
        int nextVersionNumber, IReadOnlyList<FormDraftQuestion>? activeQuestions, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(draft);

        var contentHash = ComputeContentHash(name, draft);
        var issues = new List<FormPublicationIssueResponse>();
        Error? failure = null;

        var completeness = FormVersion.CheckCompleteness(name, draft);
        if (completeness.IsFailure)
        {
            failure = completeness.Error;
            AppendCompletenessIssues(name, draft, issues);
        }

        var catalogError = await CheckCatalogQuestionsAsync(draft, issues, ct);
        failure ??= catalogError;

        var structured = FormStructuredVersionBuilder.ToStructuredVersion(definitionId, Guid.Empty, Math.Max(1, nextVersionNumber), prefix, name, draft, contentHash);
        var channelCheck = channel.Check(structured);
        if (!channelCheck.IsValid)
        {
            var mappedChannelIssues = channelCheck.Issues
                .Take(FormLimits.MaxPublicationIssues)
                .Select(FormStructuredVersionBuilder.ToIssueResponse)
                .ToArray();
            issues.AddRange(mappedChannelIssues);
            failure ??= FormPublicationErrors.ChannelIssues(mappedChannelIssues);
        }

        var cappedIssues = issues.Count <= FormLimits.MaxPublicationIssues
            ? issues
            : [.. issues.Take(FormLimits.MaxPublicationIssues)];
        var changes = BuildChanges(draft, activeQuestions);
        return new FormDraftPublicationCheck(contentHash, cappedIssues, changes, failure);
    }

    /// <summary>Quien pidió publicar sigue con <c>forms.publish</c>: si lo perdió antes de tocar el canal, la publicación no sale (§6.4).</summary>
    public async Task<bool> CanStillPublishAsync(CancellationToken ct) =>
        currentUser.UserId is { } actorId && await permissions.HasPermissionAsync(actorId, Permissions.Forms.Publish, ct);

    private async Task<Error?> CheckCatalogQuestionsAsync(FormDraft draft, List<FormPublicationIssueResponse> issues,
        CancellationToken ct)
    {
        Guid[] catalogIds = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        if (catalogIds.Length == 0) return null;

        var catalogsById = new Dictionary<Guid, FormCatalogStoredRow>(catalogIds.Length);
        foreach (var catalogId in catalogIds)
        {
            if (await catalogReader.FindAsync(catalogId, ct) is { } found) catalogsById[catalogId] = found;
        }

        var states = await filtersPolicy.DecideStatesAsync([.. catalogsById.Values], ct);
        var presentationCache = new Dictionary<Guid, FormCatalogPresentationRow?>();
        DisplayFormatContext? culture = null;
        Error? firstError = null;

        for (var index = 0; index < draft.Questions.Count; index++)
        {
            var question = draft.Questions[index];
            if (question.CatalogId is not { } catalogId) continue;

            if (!catalogsById.TryGetValue(catalogId, out var catalog) || !catalog.IsActive || states[catalogId].Reason is not null)
            {
                issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                    $"questions.{index}.catalogId", FormDraftErrors.CatalogUnavailableCode, null, null));
                firstError ??= FormDraftErrors.CatalogUnavailable(index);
                continue;
            }

            if (catalog.Source != FormCatalogSource.Manual) continue;

            var (manualError, resolvedCulture) = await CheckManualCatalogQuestionAsync(index, question, catalog, culture,
                presentationCache, issues, ct);
            culture = resolvedCulture;
            firstError ??= manualError;
        }

        return firstError;
    }

    private async Task<(Error? Error, DisplayFormatContext? Culture)> CheckManualCatalogQuestionAsync(
        int index,
        FormDraftQuestion question,
        FormCatalogStoredRow catalog,
        DisplayFormatContext? culture,
        Dictionary<Guid, FormCatalogPresentationRow?> presentationCache,
        List<FormPublicationIssueResponse> issues,
        CancellationToken ct)
    {
        if (!presentationCache.TryGetValue(catalog.Id, out var storedPresentation))
        {
            storedPresentation = await catalogReader.FindPresentationAsync(catalog.Id, ct);
            presentationCache[catalog.Id] = storedPresentation;
        }

        if (storedPresentation is null)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogUnavailableCode, null, null));
            return (FormDraftErrors.CatalogUnavailable(index), culture);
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
            var error = ownPresentation is not null
                ? FormDraftErrors.QuestionInvalid(index)
                : FormDraftErrors.CatalogPresentationInvalid(index);
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.presentation", code, null, null));
            return (error, culture);
        }

        var maxOptions = question.Type == FormQuestionType.MultiChoice
            ? FormLimits.MaxMultiChoiceOptions
            : FormLimits.MaxCatalogChoiceOptions;
        if (catalog.ActiveItems > maxOptions)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogTooLargeCode, maxOptions, catalog.ActiveItems));
            return (FormDraftErrors.CatalogTooLarge(index), culture);
        }

        string[] fieldKeys = [.. layout.Fields.Values.Select(field => field.Key).Distinct(StringComparer.Ordinal)];
        var batch = await catalogReader.ListActiveItemBatchAsync(catalog.Id, fieldKeys, afterPosition: null, take: maxOptions + 1, ct);
        if (batch.Count > maxOptions)
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.catalogId", FormDraftErrors.CatalogTooLargeCode, maxOptions, Math.Max(catalog.ActiveItems, batch.Count)));
            return (FormDraftErrors.CatalogTooLarge(index), culture);
        }

        if (batch.Count == 0) return (null, culture);

        culture ??= await values.CultureAsync(ct);
        var built = await presentations.BuildAsync(layout, batch, culture, ct);
        if (built.Any(item => item.Issue is not null))
        {
            issues.Add(new FormPublicationIssueResponse(question.FieldId, null, null,
                $"questions.{index}.presentation", FormDraftErrors.CatalogPresentationInvalidCode, null, null));
            return (FormDraftErrors.CatalogPresentationInvalid(index), culture);
        }

        return (null, culture);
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

        for (var i = 0; i < draft.Titles.Count; i++)
        {
            var title = draft.Titles[i];
            if (string.IsNullOrWhiteSpace(title.Text))
                issues.Add(new FormPublicationIssueResponse(null, title.TitleId, null, $"titles.{i}.text", FormPublicationErrors.IncompleteCode, null, null));

            var nextStartsBeforeSameOrEarlier = i + 1 < draft.Titles.Count && draft.Titles[i + 1].Start <= title.Start;
            if (title.Start < 0 || title.Start >= draft.Questions.Count || nextStartsBeforeSameOrEarlier)
                issues.Add(new FormPublicationIssueResponse(null, title.TitleId, null, $"titles.{i}.start", FormPublicationErrors.IncompleteCode, null, null));
        }
    }

    private static readonly JsonSerializerOptions ComparisonJsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    private static bool QuestionsEqual(FormDraftQuestion left, FormDraftQuestion right) =>
        string.Equals(
            JsonSerializer.Serialize(left, ComparisonJsonOptions),
            JsonSerializer.Serialize(right, ComparisonJsonOptions),
            StringComparison.Ordinal);
}
