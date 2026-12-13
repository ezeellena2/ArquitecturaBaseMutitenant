using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

internal sealed class FormTemplateLibraryService(IFormTemplateLibraryReader reader, IRequestValidator validator,
    TimeProvider clock, ILogger<FormTemplateLibraryService> logger) : IFormTemplateLibraryService
{
    public Task<Result<PagedResult<FormLibraryItemResponse>>> ListAsync(FormLibraryListRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormLibraryItemResponse>>(logger, clock, "ListFormTemplateLibrary", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await reader.ListAsync(request, ct);
        });

    public Task<Result<PagedResult<FormLibraryCategoryResponse>>> ListCategoriesAsync(FormLibraryCategoryRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormLibraryCategoryResponse>>(logger, clock, "ListFormTemplateLibraryCategories", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            return await reader.ListCategoriesAsync(request, ct);
        });

    public Task<Result<FormLibraryDetailResponse>> GetAsync(Guid templateId, CancellationToken ct) =>
        OperationLog.RunAsync<FormLibraryDetailResponse>(logger, clock, "GetFormTemplateLibraryDetail", async () =>
        {
            if (await reader.FindAsync(templateId, ct) is not { } row) return FormTemplateErrors.NotFound;
            var draft = FormTemplateDraft.Read(row.Snapshot);
            return new FormLibraryDetailResponse(row.Id, row.VersionNumber, row.Name, draft.Description,
                row.Category, draft.Audience, draft.SuggestedPrefix ?? FormDefinition.SuggestPrefix(row.Name),
                draft.SubmitLabel ?? string.Empty, draft.Questions, draft.Titles, draft.Catalogs,
                draft.Rules, draft.PdfDesign is not null, row.UsedIn)
            {
                Reading = draft.Reading,
            };
        });

}
