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

internal sealed class FormTemplateCategoryService(IFormTemplateRepository repository, IFormTemplateReader reader,
    IRequestValidator validator, IUnitOfWork unitOfWork, FormTemplateAuditWriter audit, TimeProvider clock,
    ILogger<FormTemplateCategoryService> logger) : IFormTemplateCategoryService
{
    public Task<Result<PagedResult<PlatformFormTemplateCategoryResponse>>> ListAsync(FormTemplateCategoryListRequest query, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PlatformFormTemplateCategoryResponse>>(logger, clock, "ListFormTemplateCategories", async () =>
        {
            if (await validator.ValidateAsync(query, ct) is { } invalid) return invalid;
            return await reader.ListCategoriesAsync(query, ct);
        });

    public Task<Result<PlatformFormTemplateCategoryResponse>> CreateAsync(FormTemplateCategoriesWrite request, CancellationToken ct) =>
        OperationLog.RunAsync<PlatformFormTemplateCategoryResponse>(logger, clock, "CreateFormTemplateCategory", async () =>
        {
            var reason = FormTemplateWriteGuard.CheckReason(request.Reason);
            if (reason.IsFailure) return reason.Error;
            var result = await unitOfWork.ExecuteInTransactionAsync<Result<FormTemplateCategory>>(async token =>
            {
                await repository.LockCategoriesAsync(token);
                var position = await repository.FindLastCategoryPositionAsync(token);
                var category = FormTemplateCategory.Create(request.Name, checked(position + 1));
                if (category.IsFailure) return FormTemplateWriteGuard.BadName(request.Name, FormTemplateLimits.CategoryName);
                repository.Add(category.Value);
                var changes = new SecurityEventChanges();
                changes.AddCount("forms.templateCategoryPosition", null, category.Value.Position);
                audit.RecordCategory(category.Value.Id, reason.Value, changes);
                return category;
            }, CommitPolicy.OnSuccess, ct);
            if (result.IsFailure) return result.Error;
            var saved = result.Value;
            return new PlatformFormTemplateCategoryResponse(saved.Id, saved.Name, saved.Position, 0, saved.Version);
        });

    public Task<Result<VersionResponse>> UpdateAsync(Guid categoryId, FormTemplateCategoriesWrite request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "UpdateFormTemplateCategory", async () =>
        {
            var result = await ChangeAsync(categoryId, request.Version, request.Reason, (category, _) =>
            {
                var renamed = category.Rename(request.Name);
                if (renamed.IsSuccess) repository.MarkUpdated(category);
                return Task.FromResult(renamed.IsSuccess ? renamed :
                    Result.Failure(FormTemplateWriteGuard.BadName(request.Name, FormTemplateLimits.CategoryName)));
            }, ct);
            return VersionResponse.Of(result);
        });

    public Task<Result<VersionResponse>> MoveAsync(Guid categoryId, FormTemplateCategoryMove request, CancellationToken ct) =>
        OperationLog.RunAsync<VersionResponse>(logger, clock, "MoveFormTemplateCategory", async () =>
        {
            if (!Enum.IsDefined(request.Direction)) return FieldErrors.Validation("direction", ValidationTexts.FilterInvalid);
            var result = await ChangeAsync(categoryId, request.Version, request.Reason,
                (category, token) => MoveAsync(category, request.Direction, token), ct);
            return VersionResponse.Of(result);
        });

    public Task<Result> DeleteAsync(Guid categoryId, FormTemplateTransition request, CancellationToken ct) =>
        OperationLog.RunAsync(logger, clock, "DeleteFormTemplateCategory", async () =>
        {
            var result = await ChangeAsync(categoryId, request.Version, request.Reason, async (category, token) =>
            {
                if (await repository.CategoryHasTemplatesAsync(category.Id, token)) return FormTemplateCategoryErrors.InUse;
                repository.Remove(category);
                return Result.Success();
            }, ct);
            return result.IsSuccess ? Result.Success() : Result.Failure(result.Error);
        });

    private Task<Result<FormTemplateCategory>> ChangeAsync(Guid id, uint? version, string? reasonText,
        Func<FormTemplateCategory, CancellationToken, Task<Result>> change, CancellationToken ct)
    {
        var reason = FormTemplateWriteGuard.CheckReason(reasonText);
        if (reason.IsFailure) return Task.FromResult(Result.Failure<FormTemplateCategory>(reason.Error));
        if (FormTemplateWriteGuard.CheckVersionInput(version) is { } invalid)
            return Task.FromResult(Result.Failure<FormTemplateCategory>(invalid));
        return unitOfWork.ExecuteInTransactionAsync<Result<FormTemplateCategory>>(async token =>
        {
            await repository.LockCategoriesAsync(token);
            var category = await repository.FindCategoryAsync(id, token);
            if (category is null) return FormTemplateCategoryErrors.NotFound;
            FormTemplateWriteGuard.CheckVersion(category, version);
            var position = category.Position;
            var changed = await change(category, token);
            if (changed.IsFailure) return changed.Error;
            var changes = new SecurityEventChanges();
            changes.AddCount("forms.templateCategoryPosition", position, category.Position);
            audit.RecordCategory(category.Id, reason.Value, changes);
            return category;
        }, CommitPolicy.OnSuccess, ct);
    }

    private async Task<Result> MoveAsync(FormTemplateCategory category, FormCatalogMoveDirection direction, CancellationToken ct)
    {
        var neighbor = await repository.FindAdjacentCategoryAsync(category.Position, direction, ct);
        if (neighbor is null) return FormTemplateCategoryErrors.MoveOutOfRange;
        category.SwapPosition(neighbor);
        return Result.Success();
    }
}
