using ArquitecturaBaseMultitenant.Application.Common.Logging;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Common.Validation;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging;

namespace ArquitecturaBaseMultitenant.Application.Modules.Forms.Services;

/// <summary>Resuelve la bandeja y la espera más antigua según los roles vigentes de quien consulta.</summary>
internal sealed class FormApprovalQueueService(IFormApprovalReader reader, IFormFolderReader folderReader, FormApprovalAccessGuard approvals,
    FormRecordRespondentResolver respondents, ICurrentUser currentUser, IRequestValidator validator, TimeProvider clock,
    ILogger<FormApprovalQueueService> logger) : IFormApprovalQueueService
{
    public Task<Result<FormApprovalSummary>> SummaryAsync(FormApprovalPageRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormApprovalSummary>(logger, clock, "SummarizeFormApprovals", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (await ViewerAsync(ct) is not { } viewer) return FormApprovalAccessGuard.Forbidden;

            // El orden del Inicio es por antigüedad. Basta una consulta adicional para la primera tarea, sin recorrer formularios.
            var page = await reader.ListHomePendingAsync(viewer, request, ct);
            var first = page.Items.Count == 0 ? null : page.Items[0];
            string? number = null;
            if (request.Page == 1 && first is not null)
            {
                var tasks = await reader.ListAsync(first.DefinitionId, viewer, new FormApprovalPageRequest(), ct);
                var task = tasks.Items.Count == 0 ? null : tasks.Items[0];
                if (task is null || task.TaskId != first.FirstTaskId) return FormApprovalErrors.NotFound;
                number = FormRecord.FormatDisplayNumber(task.Prefix, task.Number);
            }
            return new FormApprovalSummary([.. page.Items.Select(row => new PendingFormApprovalsResponse(
                row.DefinitionId, row.Name, row.Count))], page.TotalCount, page.HasNext,
                number, number is null ? null : first?.FirstRequestedAtUtc)
            {
                OldestTaskId = number is null ? null : first?.FirstTaskId,
            };
        });

    public Task<Result<PagedResult<PendingFormApprovalsResponse>>> ListPendingAsync(FormApprovalPageRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<PendingFormApprovalsResponse>>(logger, clock, "ListPendingFormApprovals", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (request.FolderId is not null && request.WithoutFolder) return FormFolderErrors.InvalidFilter;
            if (await ViewerAsync(ct) is not { } viewer) return FormApprovalAccessGuard.Forbidden;
            var page = await reader.ListPendingAsync(viewer, request, ct);
            var badges = page.Items.Count == 0 ? null
                : await folderReader.ListFormBadgesAsync([.. page.Items.Select(row => row.DefinitionId)], FormFolderLimits.MaxRowFolderBadges, ct);
            return page.Map(row =>
            {
                var summary = badges?.GetValueOrDefault(row.DefinitionId);
                return new PendingFormApprovalsResponse(row.DefinitionId, row.Name, row.Count)
                {
                    Folders = summary?.Badges ?? [],
                    FolderCount = summary?.TotalCount ?? 0,
                };
            });
        });

    public Task<Result<PagedResult<FormApprovalItemResponse>>> ListAsync(Guid definitionId, FormApprovalPageRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<PagedResult<FormApprovalItemResponse>>(logger, clock, "ListFormApprovals", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (await ViewerAsync(ct) is not { } viewer) return FormApprovalAccessGuard.Forbidden;
            if (!await reader.CanSeeFormAsync(definitionId, ct)) return FormApprovalErrors.NotFound;
            var page = await reader.ListAsync(definitionId, viewer, request, ct);
            return page.WithItems(await ItemsAsync(page.Items, ct));
        });

    public Task<Result<FormApprovalDetailResponse>> GetAsync(Guid definitionId, Guid taskId, CancellationToken ct) =>
        OperationLog.RunAsync<FormApprovalDetailResponse>(logger, clock, "GetFormApproval", async () =>
        {
            if (await ViewerAsync(ct) is not { } viewer) return FormApprovalAccessGuard.Forbidden;
            var row = await reader.FindAsync(definitionId, taskId, viewer, ct);
            if (row is null) return FormApprovalErrors.NotFound;
            var items = await ItemsAsync([row], ct);
            var item = items[0];
            return new FormApprovalDetailResponse(item.TaskId, item.RecordId, item.DisplayNumber, item.SubmittedAtUtc,
                item.RoleName, item.Respondent, row.Version, row.ReasonRequired, row.FormName);
        });

    public Task<Result<FormApprovalContinuationResponse>> ContinueAsync(Guid definitionId, Guid taskId,
        FormApprovalContinuationRequest request, CancellationToken ct) =>
        OperationLog.RunAsync<FormApprovalContinuationResponse>(logger, clock, "ContinueFormApprovals", async () =>
        {
            if (await validator.ValidateAsync(request, ct) is { } invalid) return invalid;
            if (await ViewerAsync(ct) is not { } viewer) return FormApprovalAccessGuard.Forbidden;
            var slice = await reader.ContinueAsync(definitionId, taskId, viewer, request, ct);
            return slice is null ? FormApprovalErrors.NotFound
                : new FormApprovalContinuationResponse(await ItemsAsync(slice.Items, ct), slice.Position, slice.Total);
        });

    private Task<FormApprovalViewer?> ViewerAsync(CancellationToken ct) =>
        approvals.FindViewerAsync(currentUser.Access == Access.Business ? currentUser.UserId : null, ct);

    private async Task<IReadOnlyList<FormApprovalItemResponse>> ItemsAsync(IEnumerable<FormApprovalQueueRow> rows, CancellationToken ct)
    {
        var items = rows.ToArray();
        var names = await respondents.FindNamesAsync(items.Where(row => row.RespondentKind.HasValue)
            .Select(row => (row.RespondentKind!.Value, row.RespondentId)), ct);
        return
        [
            .. items.Select(row => new FormApprovalItemResponse(row.TaskId, row.RecordId,
                FormRecord.FormatDisplayNumber(row.Prefix, row.Number), row.SubmittedAtUtc, row.RoleName,
                row.RespondentKind is { } kind ? new FormApprovalRespondentResponse(kind, names.Respondent(kind, row.RespondentId).Name) : null)),
        ];
    }
}
