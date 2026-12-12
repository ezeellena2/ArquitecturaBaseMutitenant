using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Forms.Controllers;

[ApiController]
[Route("api/organization/forms/{id:guid}/suggestions")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
[HasPermission(Permissions.Forms.SuggestionsManage)]
public sealed class BusinessFormSuggestionsController(IFormSuggestionService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<FormSuggestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetSuggestions([FromRoute] Guid id, CancellationToken ct) =>
        (await service.GetAsync(id, ct)).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType<FormSuggestionsUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SaveSuggestions([FromRoute] Guid id, [FromBody] FormSuggestionsHttpRequest request,
        CancellationToken ct) => (await service.SaveAsync(id, request.Revision, request.Suggestions, ct)).ToActionResult(this);

    [HttpGet("revisions")]
    [ProducesResponseType<PagedResult<FormSuggestionRevisionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSuggestionRevisions([FromRoute] Guid id, [FromQuery] FormSuggestionPageHttpQuery query,
        CancellationToken ct) => (await service.ListRevisionsAsync(id, Page(query), ct)).ToActionResult(this);

    [HttpGet("revisions/{revision:int}")]
    [ProducesResponseType<FormSuggestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetSuggestionRevision([FromRoute] Guid id, [FromRoute] int revision, CancellationToken ct) =>
        (await service.GetRevisionAsync(id, revision, ct)).ToActionResult(this);

    [HttpGet("options/forms")]
    [ProducesResponseType<PagedResult<FormSuggestionDestinationResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSuggestionDestinations([FromRoute] Guid id, [FromQuery] FormSuggestionPageHttpQuery query,
        CancellationToken ct) => (await service.ListDestinationsAsync(id, Page(query), ct)).ToActionResult(this);

    [HttpGet("options/forms/{destinationId:guid}/questions")]
    [ProducesResponseType<FormSuggestionQuestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSuggestionDestinationQuestions([FromRoute] Guid id, [FromRoute] Guid destinationId,
        CancellationToken ct) => (await service.ListDestinationQuestionsAsync(id, destinationId, ct)).ToActionResult(this);

    [HttpGet("options/questions/{fieldId:guid}/options")]
    [ProducesResponseType<PagedResult<FormRuleQuestionOptionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListSuggestionQuestionOptions([FromRoute] Guid id, [FromRoute] Guid fieldId,
        [FromQuery] FormSuggestionPageHttpQuery query, CancellationToken ct) =>
        (await service.ListQuestionOptionsAsync(id, fieldId, Page(query), ct)).ToActionResult(this);

    private static FormSuggestionPageRequest Page(FormSuggestionPageHttpQuery query) => new()
    {
        Page = query.Page ?? PagedRequest.DefaultPage,
        PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        Search = query.Search,
    };
}
