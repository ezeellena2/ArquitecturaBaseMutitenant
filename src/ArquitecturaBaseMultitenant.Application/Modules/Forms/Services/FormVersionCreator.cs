using System.Text.Json;
using System.Text.Json.Serialization;
using ArquitecturaBaseMultitenant.Application.Common.Formatting;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.StructuredData;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Resultado de comprobar un borrador antes de publicar (E14, §6.3, §6.4 y §6b.1).</summary>
internal sealed record FormDraftPublicationCheck(
    string ContentHash,
    IReadOnlyList<FormPublicationIssueResponse> Issues,
    IReadOnlyList<FormPublicationChangeResponse> Changes,
    Error? Failure);

/// <summary>Versión sellada junto con su publicación inicial y su trabajo de descubrimiento (E14, §6.4).</summary>
internal sealed record CreatedFormPublication(FormVersion Version, FormPublication Publication, FormPublicationWork Work);

/// <summary>
/// Arma el <c>ContentHash</c> canónico, comprueba el borrador contra completitud, catálogos a mano (T22 y T23) y límites puros del canal
/// estructurado, calcula los cambios frente a la versión activa y sella una nueva <see cref="FormVersion"/> con su publicación (E14, B5).
/// </summary>
internal sealed class FormVersionCreator(
    IFormCatalogRepository catalogRepository,
    IFormCatalogReader catalogReader,
    FormCatalogFiltersPolicy filtersPolicy,
    FormCatalogPresentationBuilder presentations,
    FormCatalogFieldValuePolicy values,
    IStructuredFormChannel channel,
    IExecutionActorFactory actors)
{
    public static string ComputeContentHash(string name, FormDraft draft)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(draft);
        return draft.ComputeContentHash(name);
    }

    public static StructuredFormVersion ToStructuredVersion(Guid definitionId, Guid versionId, int number, string prefix,
        string name, FormDraft draft, string contentHash)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(contentHash);
        return BuildStructuredVersion(definitionId, versionId, number, prefix, name, draft.Audience, draft.SubmitLabel,
            draft.Questions, draft.Titles, contentHash);
    }

    public static StructuredFormVersion ToStructuredVersion(FormVersion version, string prefix)
    {
        ArgumentNullException.ThrowIfNull(version);
        ArgumentNullException.ThrowIfNull(prefix);
        return BuildStructuredVersion(version.DefinitionId, version.Id, version.Number, prefix, version.Name, version.Audience,
            version.SubmitLabel, version.ReadQuestions(), version.ReadTitles(), version.ContentHash);
    }

    public static StructuredFormVersion ToStructuredVersion(FormStoredPublishedVersionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return BuildStructuredVersion(
            row.DefinitionId,
            row.VersionId,
            row.Number,
            row.Prefix,
            row.Name,
            row.Audience,
            row.SubmitLabel,
            FormDraft.QuestionsFromJson(row.QuestionsJson),
            FormDraft.TitlesFromJson(row.TitlesJson),
            row.ContentHash);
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

    public Task LockDraftCatalogsAsync(FormDraft draft, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(draft);
        Guid[] ids = [.. draft.Questions.Select(question => question.CatalogId).OfType<Guid>().Distinct()];
        return ids.Length == 0 ? Task.CompletedTask : catalogRepository.LockAsync(ids, ct);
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

        var structured = ToStructuredVersion(definitionId, Guid.Empty, Math.Max(1, nextVersionNumber), prefix, name, draft, contentHash);
        var channelCheck = channel.Check(structured);
        if (!channelCheck.IsValid)
        {
            var mappedChannelIssues = channelCheck.Issues
                .Take(FormLimits.MaxPublicationIssues)
                .Select(ToIssueResponse)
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

    public async Task<Result<CreatedFormPublication>> CreateAsync(FormDefinition definition, FormDefinitionState state,
        int nextVersionNumber, DateTime nowUtc, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(state);

        var actor = await actors.CaptureAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (actor.Value.TenantId is not { } tenantId || tenantId == Guid.Empty) return AccessErrors.Wrong;

        var sealedVersion = FormVersion.Seal(definition, nextVersionNumber, actor.Value.OwnerUserId, nowUtc);
        if (sealedVersion.IsFailure) return sealedVersion.Error;

        var publication = FormPublication.Create(definition.Id, sealedVersion.Value.Id, actor.Value.OwnerUserId, nowUtc);
        var work = FormPublicationWork.Create(publication.Id, tenantId, actor.Value.OwnerUserId, actor.Value.Culture, actor.Value.TimeZoneId);
        state.LockPrefix(nowUtc);

        return new CreatedFormPublication(sealedVersion.Value, publication, work);
    }

    public static FormPublicationIssueResponse ToIssueResponse(StructuredFormIssue issue) =>
        new(issue.FieldId, issue.TitleId, issue.ChoiceId, issue.Path, issue.Code, issue.Limit, issue.Length);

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

    private static StructuredFormVersion BuildStructuredVersion(Guid definitionId, Guid versionId, int number, string prefix,
        string name, FormAudience audience, string submitLabel, IReadOnlyList<FormDraftQuestion> questions,
        IReadOnlyList<FormDraftTitle> titles, string contentHash) =>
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
            contentHash);

    private static StructuredFormAudience MapAudience(FormAudience audience) => audience switch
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
        _ => StructuredQuestionType.MultiChoice,
    };

    private static StructuredFormQuestion MapQuestion(FormDraftQuestion question) =>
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
            [.. question.Options.Select(option => new StructuredQuestionChoice(option.ChoiceId, option.Label))]);
}
