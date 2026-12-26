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

/// <summary>Lee la versión publicada de un formulario que el miembro de la sesión puede completar en la app.</summary>
internal sealed class FormEntryService(FormEntryAccessGuard access, FormEntryOptionsResolver options, IFormEntryReader entries,
    IFormFolderReader folderReader, IRequestValidator validator, TimeProvider clock, ILogger<FormEntryService> logger) : IFormEntryService
{
    public Task<Result<PagedResult<FormEntryListItemResponse>>> ListAsync(ListFormEntriesRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormEntryListItemResponse>>(logger, clock, "ListFormEntries", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.FolderId is not null && request.WithoutFolder) return FormFolderErrors.InvalidFilter;
            var member = await access.CheckMemberAsync(ct);
            if (member.IsFailure) return member.Error;
            var page = await entries.ListAsync(member.Value, request, ct);
            if (page.Items.Count == 0) return page;
            var badges = await folderReader.ListFormBadgesAsync([.. page.Items.Select(form => form.Id)], FormFolderLimits.MaxRowFolderBadges, ct);
            return page.Map(form => badges.TryGetValue(form.Id, out var summary)
                ? form with { Folders = summary.Badges, FolderCount = summary.TotalCount }
                : form);
        });

    public Task<Result<FormEntryResponse>> GetEntryAsync(Guid formId, CancellationToken ct) =>
        OperationLog.RunAsync<FormEntryResponse>(logger, clock, "ReadFormEntry", async () =>
        {
            var context = await access.ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.DescribeAsync(context.Value.Version, context.Value.Respondent, ct);
        });

    public Task<Result<PagedResult<FormEntryOptionResponse>>> ListOptionsAsync(Guid formId, Guid fieldId,
        FormEntryOptionsRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormEntryOptionResponse>>(logger, clock, "ListFormEntryOptions", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            var context = await access.ResolveAsync(formId, ct);
            if (context.IsFailure) return context.Error;
            return await options.ListAsync(context.Value.Version, fieldId, context.Value.Respondent, request, ct);
        });
}
