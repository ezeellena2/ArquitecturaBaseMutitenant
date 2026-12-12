using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Resources;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormSuggestionService(IFormSuggestionRepository revisions, IFormPublicationRepository publications, IFormReader forms,
    FormRuleOptionsBuilder options, FormSuggestionAccessGuard access, IUnitOfWork unitOfWork, TimeProvider clock,
    ILogger<FormSuggestionService> logger) : IFormSuggestionService
{
    public Task<Result<FormSuggestionsResponse>> GetAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormSuggestionsResponse>(logger, clock, "ReadFormSuggestions", async () =>
        {
            var source = await CheckSourceAsync(formId, ct);
            if (source.IsFailure) return source.Error;

            var current = await revisions.FindCurrentAsync(formId, ct);
            var saved = FormSuggestionPolicy.Read(current);
            var targets = await ListSelectedAsync(saved, ct);
            var editor = await DescribeEditorAsync(source.Value, saved, targets, FormSuggestionPolicy.ReadEditor(current), ct);
            var effective = await access.AssistantEnabledAsync(ct) ? saved : [.. saved.Select(item => item with { Mode = FormSuggestionMode.Always })];
            return new FormSuggestionsResponse(current?.Revision ?? 0, effective, editor.Source, editor.Destinations);
        });

    public Task<Result<FormSuggestionsUpdatedResponse>> SaveAsync(Guid formId, int revision, IReadOnlyList<FormSuggestion>? suggestions,
        CancellationToken ct) => OperationLog.RunAsync<FormSuggestionsUpdatedResponse>(logger, clock, "SaveFormSuggestions", async () =>
        {
            if (revision is < 0 or int.MaxValue) return FormSuggestionPolicy.Invalid("revision");
            if (suggestions is not { Count: <= FormSuggestionLimits.PerForm }) return FormSuggestionPolicy.Invalid("suggestions");
            var actor = await access.CheckAsync(ct);
            if (actor.IsFailure) return actor.Error;
            return await unitOfWork.ExecuteInTransactionAsync(c => SaveCoreAsync(formId, revision, suggestions, c), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<PagedResult<FormSuggestionRevisionResponse>>> ListRevisionsAsync(Guid formId, FormSuggestionPageRequest page,
        CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormSuggestionRevisionResponse>>(logger, clock, "ListFormSuggestionRevisions", async () =>
        {
            var source = await CheckSourceAsync(formId, ct, page);
            if (source.IsFailure) return source.Error;

            var saved = await revisions.ListRevisionsAsync(formId, page, ct);
            if (saved.Items.Count == 0) return PagedResult.Empty<FormSuggestionRevisionResponse>(page);
            var authors = await options.ReadAuthorsAsync([.. saved.Items.Select(item => item.CreatedByUserId).Distinct()], ct);
            return saved.Map(item => new FormSuggestionRevisionResponse(item.Revision,
                authors.GetValueOrDefault(item.CreatedByUserId) ?? FormsTexts.Get("RecordExport.Respondent.Unknown"), item.CreatedAtUtc));
        });

    public Task<Result<FormSuggestionsResponse>> GetRevisionAsync(Guid formId, int revision, CancellationToken ct) =>
        OperationLog.RunAsync<FormSuggestionsResponse>(logger, clock, "ReadFormSuggestionRevision", async () =>
        {
            var source = await CheckSourceAsync(formId, ct);
            if (source.IsFailure) return source.Error;
            var saved = await revisions.FindRevisionAsync(formId, revision, ct);
            return saved is not null && FormSuggestionPolicy.ReadEditor(saved) is { } editor
                ? new FormSuggestionsResponse(saved.Revision, FormSuggestionPolicy.Read(saved), editor.Source, editor.Destinations)
                : FormSuggestionErrors.RevisionNotFound;
        });

    public Task<Result<PagedResult<FormSuggestionDestinationResponse>>> ListDestinationsAsync(Guid formId, FormSuggestionPageRequest page,
        CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormSuggestionDestinationResponse>>(logger, clock, "ListFormSuggestionDestinations", async () =>
        {
            var source = await CheckSourceAsync(formId, ct, page);
            if (source.IsFailure) return source.Error;
            return source.Value.AppOnly ? PagedResult.Empty<FormSuggestionDestinationResponse>(page)
                : await revisions.ListCompatibleAsync(formId, source.Value.Audience, page, ct);
        });

    public Task<Result<FormSuggestionQuestionsResponse>> ListDestinationQuestionsAsync(Guid formId, Guid destinationId, CancellationToken ct) =>
        OperationLog.RunAsync<FormSuggestionQuestionsResponse>(logger, clock, "ReadFormSuggestionDestinationQuestions", async () =>
        {
            var source = await CheckSourceAsync(formId, ct);
            if (source.IsFailure) return source.Error;
            if (source.Value.AppOnly || destinationId == formId) return FormDefinitionErrors.NotFound;

            var targets = await revisions.ListDestinationsAsync([destinationId], ct);
            if (targets.Count == 0 || FormSuggestionPolicy.DestinationState(targets[0], source.Value.Audience)
                != FormSuggestionDestinationState.Available) return FormDefinitionErrors.NotFound;

            var questions = FormSuggestionPolicy.Questions(source.Value).Values;
            return new FormSuggestionQuestionsResponse([.. FormSuggestionPolicy.Questions(targets[0]).Values
                .Select(destination => ToQuestion(destination) with
                {
                    SourceQuestionIds = [.. questions.Where(question => FormSuggestionPolicy.CanMap(question, destination)).Select(question => question.FieldId)],
                }).Where(question => question.SourceQuestionIds is { Count: > 0 })]);
        });

    public Task<Result<PagedResult<FormRuleQuestionOptionResponse>>> ListQuestionOptionsAsync(Guid formId, Guid fieldId,
        FormSuggestionPageRequest page, CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormRuleQuestionOptionResponse>>(logger,
        clock, "ListFormSuggestionConditionOptions", async () =>
        {
            var source = await CheckSourceAsync(formId, ct, page);
            if (source.IsFailure) return source.Error;
            if (source.Value.AppOnly || !FormSuggestionPolicy.Questions(source.Value).TryGetValue(fieldId, out var question))
                return FormDefinitionErrors.NotFound;
            return await options.ListQuestionOptionsAsync(question, new FormRulePageRequest { Page = page.Page, PageSize = page.PageSize, Search = page.Search }, ct);
        });

    private async Task<Result<FormSuggestionsUpdatedResponse>> SaveCoreAsync(Guid formId, int expectedRevision,
        IReadOnlyList<FormSuggestion> suggestions, CancellationToken ct)
    {
        await revisions.LockGraphAsync(ct);
        var state = await publications.LockStateAsync(formId, ct);
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (state is null || await ReadSourceAsync(formId, ct) is not { } source) return FormDefinitionErrors.NotFound;

        var current = await revisions.FindCurrentAsync(formId, ct);
        if ((current?.Revision ?? 0) != expectedRevision) return RequestErrors.ConcurrencyConflict;
        var saved = FormSuggestionPolicy.Read(current);
        var effective = await access.AssistantEnabledAsync(ct) ? suggestions : PreserveModesWithoutAssistant(suggestions, saved);
        var targets = await ListSelectedAsync(effective, ct);
        var validation = FormSuggestionPolicy.Check(source, effective, targets, saved);
        if (validation.IsFailure) return validation.Error;

        var next = FormSuggestionPolicy.Serialize(effective);
        if (next == FormSuggestionPolicy.Serialize(saved)) return new FormSuggestionsUpdatedResponse(expectedRevision);
        if (await revisions.ExistsCycleAsync(formId, [.. effective.Select(item => item.DestinationId).Distinct()], ct))
            return FormSuggestionPolicy.Invalid("suggestions");

        var historical = FormSuggestionPolicy.ReadEditor(current);
        var editor = await DescribeEditorAsync(source, effective, targets, historical, ct);
        var allowed = (historical?.Source.SelectedOptions ?? []).Select(option => (option.FieldId, option.Id)).ToHashSet();
        if (editor.Source.SelectedOptions.Any(option => !option.Available && !allowed.Contains((option.FieldId, option.Id))))
            return FormSuggestionPolicy.Invalid("suggestions");

        var revision = FormSuggestionSet.Seal(formId, checked(expectedRevision + 1), next, FormSuggestionPolicy.SerializeEditor(editor), actor.Value,
            clock.GetUtcNow().UtcDateTime);
        revisions.Add(revision, effective);
        state.ActivateSuggestions(revision.Id);
        return new FormSuggestionsUpdatedResponse(revision.Revision);
    }

    private async Task<Result<FormSuggestionFormRow>> CheckSourceAsync(Guid formId, CancellationToken ct, FormSuggestionPageRequest? page = null)
    {
        if (page is not null && await access.ValidatePageAsync(page, ct) is { } invalid) return invalid;
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        return await ReadSourceAsync(formId, ct) is { } form ? form : FormDefinitionErrors.NotFound;
    }

    private async Task<FormSuggestionFormRow?> ReadSourceAsync(Guid formId, CancellationToken ct)
    {
        if (await forms.FindAsync(formId, ct) is not { } form) return null;
        if (form.ActiveVersion is { } active && await forms.FindPublishedVersionAsync(formId, active.Id, ct) is { } published)
            return new(formId, published.Name, published.Audience, published.AppOnly, published.VersionId,
                form.DeactivatedAtUtc, published.QuestionsJson);

        var draft = FormDraft.FromJson(form.DraftJson);
        return new(formId, form.Name, draft.Audience, draft.AppOnly, null, form.DeactivatedAtUtc, draft.QuestionsToJson());
    }

    private Task<IReadOnlyList<FormSuggestionFormRow>> ListSelectedAsync(IReadOnlyList<FormSuggestion> suggestions, CancellationToken ct) =>
        revisions.ListDestinationsAsync([.. suggestions.OfType<FormSuggestion>().Select(item => item.DestinationId).Distinct()], ct);

    private async Task<FormSuggestionEditorSnapshot> DescribeEditorAsync(FormSuggestionFormRow form, IReadOnlyList<FormSuggestion> suggestions,
        IReadOnlyList<FormSuggestionFormRow> targets, FormSuggestionEditorSnapshot? previous, CancellationToken ct)
    {
        var source = await options.DescribeSuggestionSourceAsync(form.Name, form.AppOnly, [.. FormSuggestionPolicy.Questions(form).Values],
            suggestions, previous?.Source, ct);
        var destinations = new List<FormSuggestionSelectionResponse>();
        foreach (var group in suggestions.GroupBy(item => item.DestinationId))
        {
            var historical = previous?.Destinations.FirstOrDefault(item => item.Id == group.Key);
            if (targets.FirstOrDefault(item => item.Id == group.Key) is not { } target)
            {
                if (historical is not null) destinations.Add(historical with { State = FormSuggestionDestinationState.Unavailable });
                continue;
            }

            var selected = group.SelectMany(item => item.Mappings).Select(mapping => mapping.ToFieldId).ToHashSet();
            var questions = FormSuggestionPolicy.Questions(target);
            var retained = historical?.SelectedQuestions.Where(question => selected.Contains(question.Id) && !questions.ContainsKey(question.Id)) ?? [];
            destinations.Add(new(target.Id, target.Name, FormSuggestionPolicy.DestinationState(target, form.Audience),
                [.. questions.Values.Where(field => selected.Contains(field.FieldId)).Select(ToQuestion), .. retained]));
        }
        return new FormSuggestionEditorSnapshot(source with { HasPublishedVersion = form.ActiveVersionId is not null }, destinations);
    }

    private static IReadOnlyList<FormSuggestion> PreserveModesWithoutAssistant(IReadOnlyList<FormSuggestion> suggestions, IReadOnlyList<FormSuggestion> saved) =>
        [.. suggestions.Select(item => item is null ? item! : item with
        {
            Mode = saved.FirstOrDefault(previous => previous.Id == item.Id)?.Mode ?? FormSuggestionMode.Always,
        })];

    private static FormSuggestionQuestionResponse ToQuestion(FormDraftQuestion question) => new(question.FieldId, question.Label, question.Type);

}
