using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Hosting;
using ArquitecturaBaseMultitenant.Api.Idempotency;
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
[Route("api/organization/forms")]
[Tags("Forms")]
[Access(Access.Business)]
[FeatureGate("forms")]
public sealed class BusinessFormAuthoringController(IFormProposalService proposals, IFormReadingEvidenceService reading) : ControllerBase
{
    [HttpPost("assistant-proposals")]
    [HasPermission(Permissions.Forms.Read)]
    [HasPermission(Permissions.Forms.Manage)]
    [Idempotent]
    [ProducesResponseType<FormDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> CreateForm([FromBody] CreateFormFromAssistantHttpRequest request, CancellationToken ct) =>
        (await proposals.CreateFormAsync(new CreateFormAuthoringRequest(request.TurnId, request.ProposalId), ct))
        .ToCreatedResult(this, created => $"/api/organization/forms/{created.Id}");

    [HttpPost("catalogs/assistant-proposals")]
    [HasPermission(Permissions.Forms.CatalogsRead)]
    [HasPermission(Permissions.Forms.CatalogsManage)]
    [Idempotent]
    [ProducesResponseType<FormCatalogResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> CreateCatalog([FromBody] CreateFormFromAssistantHttpRequest request, CancellationToken ct) =>
        (await proposals.CreateCatalogAsync(new CreateFormAuthoringRequest(request.TurnId, request.ProposalId), ct))
        .ToCreatedResult(this, created => $"/api/organization/forms/catalogs/{created.Id}");

    [HttpGet("{id:guid}/reading/stats")]
    [HasPermission(Permissions.Forms.Read)]
    [ProducesResponseType<FormReadingStatsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ReadingStats([FromRoute] Guid id, CancellationToken ct) =>
        (await reading.GetStatsAsync(id, ct)).ToActionResult(this);

    [HttpGet("{id:guid}/reading/examples")]
    [HasPermission(Permissions.Forms.Read)]
    [HasPermission(Permissions.Forms.RecordsRead)]
    [NoStore]
    [ProducesResponseType<PagedResult<FormReadingExampleResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ReadingExamples([FromRoute] Guid id, [FromQuery] FormReadingExamplesHttpQuery query, CancellationToken ct) =>
        (await reading.ListExamplesAsync(id, new FormReadingExamplesRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
        }, ct)).ToActionResult(this);
}
