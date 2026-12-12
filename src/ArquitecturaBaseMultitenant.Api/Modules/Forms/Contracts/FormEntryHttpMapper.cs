using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

internal static class FormEntryHttpMapper
{
    internal static FormEntryFileInput[] ToFileInputs(this IFormFileCollection files) =>
        [.. files.Select(file => new FormEntryFileInput(file.Name, file.FileName, file.ContentType, file.Length, file.OpenReadStream))];

    internal static FormEntryOptionsRequest ToRequest(this FormEntryOptionsHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? FormEntryOptionsRequest.Size,
        Search = query.Search,
        DependsOn = query.DependsOn,
    };

    internal static FormRecordCorrectionRequest ToRequest(this FormRecordCorrectionHttpRequest request, IFormFileCollection files) =>
        new(request.VersionId, request.Answers, request.Reason, request.Version, request.KeepFileIds ?? [], files.ToFileInputs());

    internal static FormRecordHistoryRequest ToHistoryRequest(this FormWorkflowPageHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
    };
}
