using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Forms.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.Forms.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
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
public sealed class BusinessFormSuggestionsController : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<FormSuggestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetSuggestions([FromRoute] Guid id) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType<FormSuggestionsUpdatedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult SaveSuggestions([FromRoute] Guid id, [FromBody] FormSuggestionsHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("revisions")]
    [ProducesResponseType<PagedResult<FormSuggestionRevisionResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListSuggestionRevisions([FromRoute] Guid id, [FromQuery] FormSuggestionPageHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("revisions/{revision:int}")]
    [ProducesResponseType<FormSuggestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetSuggestionRevision([FromRoute] Guid id, [FromRoute] int revision) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("options/forms")]
    [ProducesResponseType<PagedResult<FormSuggestionDestinationResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListSuggestionDestinations([FromRoute] Guid id, [FromQuery] FormSuggestionPageHttpQuery query) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("options/forms/{destinationId:guid}/questions")]
    [ProducesResponseType<FormSuggestionQuestionsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListSuggestionDestinationQuestions([FromRoute] Guid id, [FromRoute] Guid destinationId) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
