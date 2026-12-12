using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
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

internal sealed class FormRuleService(IFormRuleRepository revisions, IFormPublicationRepository publications, IFormReader forms,
    FormRuleOptionsBuilder options, FormRuleAccessGuard access, FormRuleReferenceGuard references, FormTemplateRuleSuggestionsBuilder suggestions,
    IConversationAgentReader assistant, IUnitOfWork unitOfWork, TimeProvider clock, ILogger<FormRuleService> logger)
    : IFormRuleService
{
    public Task<Result<FormRulesResponse>> GetAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormRulesResponse>(logger, clock, "ReadFormRules", async () =>
        {
            var form = await CheckFormAsync(formId, ct);
            if (form.IsFailure) return form.Error;
            var current = await revisions.FindCurrentAsync(formId, ct);
            var fields = await FormRuleQuestionsResolver.ReadSetAsync(forms, form.Value, ct);
            var response = await options.DescribeAsync(form.Value.Name, current, fields.Questions, form.Value.ActiveVersion is not null, ct);
            if (current is null) response = await suggestions.ApplyAsync(form.Value, fields.Questions, response, ct);
            return form.Value.DeactivatedAtUtc is null && !fields.AppOnly
                ? response with { ConversationQuota = await assistant.ReadQuotaAsync(ct) }
                : response;
        });

    public Task<Result<FormRuleRevisionUpdatedResponse>> UpdateAsync(Guid formId, int revision, IReadOnlyList<FormRule>? rules, CancellationToken ct) =>
        OperationLog.RunAsync<FormRuleRevisionUpdatedResponse>(logger, clock, "SaveFormRules", async () =>
        {
            if (revision < 0) return FieldErrors.On(FormRuleErrors.Invalid, "revision");
            var actor = await access.CheckAsync(ct);
            if (actor.IsFailure) return actor.Error;
            return await unitOfWork.ExecuteInTransactionAsync(token => UpdateCoreAsync(formId, revision, rules, token), CommitPolicy.OnSuccess, ct);
        });

    public Task<Result<PagedResult<FormRuleRevisionResponse>>> ListRevisionsAsync(Guid formId, FormRulePageRequest page, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormRuleRevisionResponse>>(logger, clock, "ListFormRuleRevisions", async () =>
        {
            var form = await CheckPageAsync(formId, page, ct);
            if (form.IsFailure) return form.Error;
            var rows = await revisions.ListRevisionsAsync(formId, page, ct);
            if (rows.Items.Count == 0) return rows.WithItems<FormRuleRevisionResponse>([]);
            var names = await options.ReadAuthorsAsync([.. rows.Items.Select(row => row.SavedByUserId).Distinct()], ct);
            return rows.Map(row => new FormRuleRevisionResponse(row.Revision, row.SavedAtUtc,
                names.GetValueOrDefault(row.SavedByUserId) ?? FormsTexts.Get("RecordExport.Respondent.Unknown")));
        });

    public Task<Result<FormRulesResponse>> GetRevisionAsync(Guid formId, int revision, CancellationToken ct) =>
        OperationLog.RunAsync<FormRulesResponse>(logger, clock, "ReadFormRuleRevision", async () =>
        {
            var form = await CheckFormAsync(formId, ct);
            if (form.IsFailure) return form.Error;
            if (await revisions.FindRevisionAsync(formId, revision, ct) is not { } saved) return FormRuleErrors.RevisionNotFound;
            return await options.DescribeAsync(form.Value.Name, saved, FormDraft.QuestionsFromJson(saved.QuestionsJson),
                form.Value.ActiveVersion is not null, ct);
        });

    public Task<Result<PagedResult<FormRuleRoleOptionResponse>>> ListRolesAsync(Guid formId, FormRulePageRequest page, CancellationToken ct) =>
        ListFormOptionsAsync(formId, page, "ListFormRuleRoles", options.ListRolesAsync, ct);

    public Task<Result<PagedResult<FormRuleMemberOptionResponse>>> ListMembersAsync(Guid formId, FormRulePageRequest page, CancellationToken ct) =>
        ListFormOptionsAsync(formId, page, "ListFormRuleMembers", options.ListMembersAsync, ct);

    public Task<Result<PagedResult<FormRuleTemplateOptionResponse>>> ListTemplatesAsync(Guid formId, FormRulePageRequest page, CancellationToken ct) =>
        ListFormOptionsAsync(formId, page, "ListFormRuleTemplates", options.ListTemplatesAsync, ct);

    public Task<Result<PagedResult<FormRuleQuestionOptionResponse>>> ListQuestionOptionsAsync(Guid formId, Guid fieldId, FormRulePageRequest page,
        CancellationToken ct) => OperationLog.RunAsync<PagedResult<FormRuleQuestionOptionResponse>>(logger, clock, "ListFormRuleQuestionOptions", async () =>
        {
            var form = await CheckPageAsync(formId, page, ct);
            if (form.IsFailure) return form.Error;
            var questions = await ReadQuestionsAsync(form.Value, ct);
            return questions.FirstOrDefault(question => question.FieldId == fieldId) is { } asked
                ? await options.ListQuestionOptionsAsync(asked, page, ct) : FormRuleErrors.QuestionNotFound;
        });

    private async Task<Result<FormRuleRevisionUpdatedResponse>> UpdateCoreAsync(Guid formId, int expectedRevision, IReadOnlyList<FormRule>? rules, CancellationToken ct)
    {
        var state = await publications.LockStateAsync(formId, ct);
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        if (state is null || await forms.FindAsync(formId, ct) is not { } form) return FormDefinitionErrors.NotFound;

        var current = state.ActiveRuleSetId is { } currentId ? await revisions.FindByIdAsync(currentId, ct) : null;
        if ((current?.Revision ?? 0) != expectedRevision) return RequestErrors.ConcurrencyConflict;
        var questions = await ReadQuestionsAsync(form, ct);
        var check = FormRulesPolicy.Check(rules, questions);
        if (check.IsFailure) return check.Error;
        var normalized = FormRulesPolicy.Normalize(rules!);
        if (FormRulesPolicy.RequiresRecordRead(normalized) && !await access.CanReadRecordsAsync(actor.Value, ct))
            return FormRuleErrors.RecordsReadRequired;
        var catalogQuestions = await references.LockCatalogsAsync(normalized, questions, ct);
        var checkedOptions = await options.CheckReferencesAsync(normalized, questions, catalogQuestions, current?.ReadRules() ?? [], ct);
        if (checkedOptions.IsFailure) return checkedOptions.Error;
        if (current?.HasSameRules(normalized) == true || (current is null && normalized.Count == 0 && form.SourceTemplateId is null))
            return new FormRuleRevisionUpdatedResponse(expectedRevision);

        var saved = FormRuleSet.Seal(formId, checked(expectedRevision + 1), normalized, actor.Value, clock.GetUtcNow().UtcDateTime,
            questions, checkedOptions.Value);
        revisions.Add(saved);
        state.ActivateRules(saved.Id);
        return new FormRuleRevisionUpdatedResponse(saved.Revision);
    }

    private Task<Result<PagedResult<T>>> ListFormOptionsAsync<T>(Guid formId, FormRulePageRequest page, string operation,
        Func<FormRulePageRequest, CancellationToken, Task<PagedResult<T>>> list, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<T>>(logger, clock, operation, async () =>
        {
            var form = await CheckPageAsync(formId, page, ct);
            if (form.IsFailure) return form.Error;
            return await list(page, ct);
        });

    private async Task<Result<FormStoredDetailRow>> CheckPageAsync(Guid formId, FormRulePageRequest page, CancellationToken ct)
    {
        if (await access.ValidatePageAsync(page, ct) is { } invalid) return invalid;
        return await CheckFormAsync(formId, ct);
    }

    private async Task<Result<FormStoredDetailRow>> CheckFormAsync(Guid formId, CancellationToken ct)
    {
        var actor = await access.CheckAsync(ct);
        if (actor.IsFailure) return actor.Error;
        return await forms.FindAsync(formId, ct) is { } form ? form : FormDefinitionErrors.NotFound;
    }

    private Task<IReadOnlyList<FormDraftQuestion>> ReadQuestionsAsync(FormStoredDetailRow form, CancellationToken ct) =>
        FormRuleQuestionsResolver.ReadAsync(forms, form, ct);
}
