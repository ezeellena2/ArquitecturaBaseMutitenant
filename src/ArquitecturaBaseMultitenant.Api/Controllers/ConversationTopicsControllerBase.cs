using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Controllers;

public sealed record ConversationTopicListHttpQuery(int? Page, int? PageSize, string? Sort, string? Search, string? Status);
public sealed record ChangeConversationTopicHttpRequest(uint Version);

[ApiController]
public abstract class ConversationTopicsControllerBase : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<PagedResult<UnansweredTopicResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListTopics([FromQuery] ConversationTopicListHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("filter-counts")]
    [ProducesResponseType<UnansweredTopicFilterCountsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetTopicFilterCounts([FromQuery] string? search) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/dismiss")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult DismissTopic([FromRoute] Guid id, [FromBody] ChangeConversationTopicHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("{id:guid}/review")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ReviewTopic([FromRoute] Guid id, [FromBody] ChangeConversationTopicHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
