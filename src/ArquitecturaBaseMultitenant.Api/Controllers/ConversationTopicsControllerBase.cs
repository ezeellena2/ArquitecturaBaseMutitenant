using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers;

public sealed record ConversationTopicListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, string? Status);
public sealed record ChangeConversationTopicHttpRequest(uint Version);

[ApiController]
public abstract class ConversationTopicsControllerBase(IConversationTopicService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<UnansweredTopicResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListTopics([FromQuery] ConversationTopicListHttpQuery query, CancellationToken ct) =>
        (await service.ListAsync(new ConversationTopicListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Sort = query.Sort,
            Search = query.Search,
            Status = query.Status,
        }, ct)).ToActionResult(this);

    [HttpGet("filter-counts")]
    [ProducesResponseType<UnansweredTopicFilterCountsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetTopicFilterCounts([FromQuery] string? search, CancellationToken ct) =>
        (await service.CountAsync(search, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/dismiss")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion("Version")]
    public async Task<IActionResult> DismissTopic([FromRoute] Guid id, [FromBody] ChangeConversationTopicHttpRequest request,
        CancellationToken ct) => (await service.DismissAsync(id, request.Version, ct)).ToActionResult(this);

    [HttpPost("{id:guid}/review")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion("Version")]
    public async Task<IActionResult> ReviewTopic([FromRoute] Guid id, [FromBody] ChangeConversationTopicHttpRequest request,
        CancellationToken ct) => (await service.ReviewAsync(id, request.Version, ct)).ToActionResult(this);
}
