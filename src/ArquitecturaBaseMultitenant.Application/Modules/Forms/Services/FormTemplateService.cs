using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Application.Resources;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateService(IFormTemplateRepository repository, IFormTemplateReader reader,
    IRequestValidator validator, FormTemplatePublicationPolicy publication, IUnitOfWork unitOfWork,
    FormTemplateAuditWriter audit, TimeProvider clock, ILogger<FormTemplateService> logger) : IFormTemplateService
{
    public Task<Result<PagedResult<FormTemplateListItemResponse>>> ListAsync(FormTemplateListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormTemplateListItemResponse>>(logger, clock, "ListFormTemplates", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await reader.ListAsync(request, ct);
        });

    public Task<Result<FormTemplateFilterCountsResponse>> CountAsync(string? search, Guid? categoryId, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplateFilterCountsResponse>(logger, clock, "CountFormTemplates", async () =>
        {
            if (await validator.ValidateAsync(new FormTemplateListRequest { Search = search }, ct) is { } invalid) return invalid;
            return await reader.CountAsync(search, categoryId, ct);
        });

    public Task<Result<FormTemplateDetailResponse>> CreateAsync(FormTemplateCreate request, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplateDetailResponse>(logger, clock, "CreateFormTemplate", async () =>
        {
            if (request.CategoryId == Guid.Empty) return FieldErrors.Validation("categoryId", ValidationTexts.Required);
            var template = FormTemplate.Create(request.Name, request.CategoryId);
            if (template.IsFailure) return FormTemplateWriteGuard.BadName(request.Name, FormsTextLimits.FormName);
            var result = await unitOfWork.ExecuteInTransactionAsync<Result<FormTemplateCategory>>(async token =>
            {
                await repository.LockCategoriesAsync(token);
                var category = await repository.FindCategoryAsync(request.CategoryId, token);
                if (category is null) return FormTemplateCategoryErrors.NotFound;
                repository.Add(template.Value);
                var changes = new SecurityEventChanges();
                changes.AddEnum<FormTemplateState>("forms.templateState", null, FormTemplateState.Draft);
                audit.RecordTemplate(template.Value.Id, "Plantilla creada", changes);
                return category;
            }, CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;
            var saved = template.Value;
            return new FormTemplateDetailResponse(saved.Id, saved.State, new(result.Value.Id, result.Value.Name),
                FormTemplateDraft.Read(saved.Draft), saved.HasUnpublishedChanges, null, null, 0, saved.Version);
        });

    public Task<Result<FormTemplateDetailResponse>> GetAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplateDetailResponse>(logger, clock, "GetFormTemplate", async () =>
        {
            var found = await reader.FindAsync(id, ct);
            return found is null ? FormTemplateErrors.NotFound : Result.Success(found);
        });

    public Task<Result<CursorResult<FormTemplateVersionResponse>>> ListVersionsAsync(Guid id, FormTemplateVersionListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<CursorResult<FormTemplateVersionResponse>>(logger, clock, "ListFormTemplateVersions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var versions = await reader.ListVersionsAsync(id, request, ct);
            return versions is null ? FormTemplateErrors.NotFound : Result.Success(versions);
        });

    public Task<Result<VersionResponse>> SaveDraftAsync(Guid id, FormTemplateSaveDraft request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "SaveFormTemplateDraft", async () =>
        {
            if (FormTemplateWriteGuard.CheckVersionInput(request.Version) is { } invalid) return invalid;
            if (request.CategoryId == Guid.Empty) return FieldErrors.Validation("categoryId", ValidationTexts.Required);
            var draft = request.Draft.Clean();
            var checkedDraft = await publication.CheckShapeAsync(draft, ct);
            if (checkedDraft.IsFailure) return checkedDraft.Error;
            var reading = checkedDraft.Value.Reading is { } configured ? configured with { WrittenByAi = false } : null;
            var package = (draft with { Reading = FormReadingResponse.Of(reading) }).ToPackage();
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormTemplate>>(async token =>
            {
                await repository.LockCategoriesAsync(token);
                var template = await repository.GetForUpdateAsync(id, token);
                if (template is null) return FormTemplateErrors.NotFound;
                FormTemplateWriteGuard.CheckVersion(template, request.Version);
                if (await repository.FindCategoryAsync(request.CategoryId, token) is null) return FormTemplateCategoryErrors.NotFound;
                var current = await CurrentVersionAsync(template, token);
                var previous = template.HasUnpublishedChanges;
                var edited = template.SaveDraft(package, request.CategoryId, current, clock.GetUtcNow().UtcDateTime);
                if (edited.IsFailure) return edited.Error;
                repository.MarkUpdated(template);
                var changes = new SecurityEventChanges();
                changes.AddBoolean("forms.templateHasUnpublishedChanges", previous, template.HasUnpublishedChanges);
                audit.RecordTemplate(template.Id, "Borrador guardado", changes);
                return template;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    public Task<Result<FormTemplatePublicationCheckResponse>> CheckPublicationAsync(Guid id, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplatePublicationCheckResponse>(logger, clock, "CheckFormTemplatePublication", async () =>
        {
            var template = await repository.FindAsync(id, ct);
            if (template is null) return FormTemplateErrors.NotFound;
            var current = await CurrentVersionAsync(template, ct);
            var check = await publication.CheckAsync(template, current, ct);
            return check.Response;
        });

    public Task<Result<FormTemplatePublishResponse>> PublishAsync(Guid id, FormTemplateTransition request, CancellationToken ct) =>
        OperationLog.RunAsync<FormTemplatePublishResponse>(logger, clock, "PublishFormTemplate", async () =>
        {
            var reason = FormTemplateWriteGuard.CheckReason(request.Reason);
            if (reason.IsFailure) return reason.Error;
            if (FormTemplateWriteGuard.CheckVersionInput(request.Version) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<(FormTemplate Template, int Number)>>(async token =>
            {
                var template = await repository.GetForUpdateAsync(id, token);
                if (template is null) return FormTemplateErrors.NotFound;
                FormTemplateWriteGuard.CheckVersion(template, request.Version);
                var current = await CurrentVersionAsync(template, token);
                var check = await publication.CheckAsync(template, current, token);
                if (check.Failure is { } failure) return failure;
                var previous = template.State;
                var result = template.Publish(current, reason.Value, audit.OperatorId, clock.GetUtcNow().UtcDateTime);
                if (result.IsFailure) return result.Error;
                if (result.Value.VersionToAdd is { } version) repository.Add(version);
                var changes = new SecurityEventChanges();
                changes.AddEnum("forms.templateState", previous, template.State);
                changes.AddCount("forms.templateVersion", current?.Number, result.Value.Number);
                audit.RecordTemplate(template.Id, reason.Value, changes);
                return (template, result.Value.Number);
            }, CommitPolicy.OnSuccess, ct);
            return saved.IsFailure ? saved.Error : new FormTemplatePublishResponse(saved.Value.Number, saved.Value.Template.Version);
        });

    public Task<Result<VersionResponse>> RetireAsync(Guid id, FormTemplateTransition request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "RetireFormTemplate", async () =>
        {
            var reason = FormTemplateWriteGuard.CheckReason(request.Reason);
            if (reason.IsFailure) return reason.Error;
            if (FormTemplateWriteGuard.CheckVersionInput(request.Version) is { } invalid) return invalid;
            var saved = await unitOfWork.ExecuteInTransactionAsync<Result<FormTemplate>>(async token =>
            {
                var template = await repository.GetForUpdateAsync(id, token);
                if (template is null) return FormTemplateErrors.NotFound;
                FormTemplateWriteGuard.CheckVersion(template, request.Version);
                var previous = template.State;
                var retired = template.Retire(reason.Value, audit.OperatorId, clock.GetUtcNow().UtcDateTime);
                if (retired.IsFailure) return retired.Error;
                var changes = new SecurityEventChanges();
                changes.AddEnum("forms.templateState", previous, template.State);
                audit.RecordTemplate(template.Id, reason.Value, changes);
                return template;
            }, CommitPolicy.OnSuccess, ct);
            return VersionResponse.Of(saved);
        });

    private Task<FormTemplateVersion?> CurrentVersionAsync(FormTemplate template, CancellationToken ct) =>
        template.PublishedVersionId is { } id ? repository.FindVersionAsync(id, ct) : Task.FromResult<FormTemplateVersion?>(null);
}
