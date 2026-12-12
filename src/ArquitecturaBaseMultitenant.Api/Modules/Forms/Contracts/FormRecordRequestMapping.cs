using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Forms;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;

internal static class FormRecordRequestMapping
{
    public static SearchFormRecordsRequest ToRequest(this SearchFormRecordsHttpRequest request) =>
        new SearchFormRecordsRequest
        {
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
            Sort = request.Sort,
            SortFieldId = request.SortFieldId,
            SortCatalogFieldId = request.SortCatalogFieldId,
            Filters = request.Filters.ToFilters(),
        };

    public static FormRecordFacetOptionsRequest ToRequest(this FormRecordFacetOptionsHttpRequest request) =>
        new FormRecordFacetOptionsRequest
        {
            Page = request.Page ?? PagedRequest.DefaultPage,
            PageSize = request.PageSize ?? PagedRequest.DefaultPageSize,
            Search = request.Search,
            Dimension = request.Dimension,
            Filters = request.Filters.ToFilters(),
        };

    public static SearchFormRecordsRequest ToRequest(this FormRecordNavigationHttpRequest request) =>
        new SearchFormRecordsRequest
        {
            Sort = request.Sort,
            SortFieldId = request.SortFieldId,
            SortCatalogFieldId = request.SortCatalogFieldId,
            Filters = request.Filters.ToFilters(),
        };

    public static FormRecordFiltersInput? ToFilters(this FormRecordFiltersHttpRequest? filters) => filters is null
        ? null
        : new FormRecordFiltersInput(
            filters.Search,
            filters.Companies,
            filters.Respondents?.Select(item => new FormRecordRespondentInput(item?.Kind, item?.Id)).ToArray(),
            filters.Versions,
            filters.Received is { } received ? new FormRecordReceivedInput(received.Preset, received.FromUtc, received.ToUtc) : null,
            filters.Conditions?.Select(item => item is null ? null : new FormRecordConditionInput(item.FieldId, item.Operator, item.Values))
                .ToArray())
        {
            Channel = filters.Channel,
            State = filters.State,
            UnresolvedActions = filters.UnresolvedActions,
        };
}
