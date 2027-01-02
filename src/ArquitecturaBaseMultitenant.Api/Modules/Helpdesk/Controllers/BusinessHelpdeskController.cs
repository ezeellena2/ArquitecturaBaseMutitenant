using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Pedidos de la organización. Los accesos al detalle se vuelven a comprobar por pedido y período.</summary>
[ApiController]
[Route("api/organization/helpdesk")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
public sealed class BusinessHelpdeskController(IHelpdeskRequestService requests, IHelpdeskRequestQueryService queries,
    IStoredFileService files, IHelpdeskVideoPlaybackService playback) : ControllerBase
{
    [HttpGet("limits")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [ProducesResponseType<HelpdeskLimitsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Limits(CancellationToken ct) =>
        (await requests.GetFormLimitsAsync(ct)).ToActionResult(this);

    [HttpGet("own-requests")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [ProducesResponseType<HelpdeskRequestPageResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListOwn([FromQuery] OwnHelpdeskRequestsHttpQuery query, CancellationToken ct) =>
        (await queries.ListOwnAsync(new HelpdeskRequestsQuery(query.Search, query.Type, query.Status?.ToString(),
            query.CreatedFromUtc, query.CreatedToUtc, query.After, query.Limit,
            onlyUnseen: query.OnlyUnseen == true)
        { Statuses = query.Statuses, Sort = query.Sort }, ct)).ToActionResult(this);

    [HttpGet("requests")]
    [HasPermission(Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType<HelpdeskRequestPageResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> List([FromQuery] HelpdeskRequestsHttpQuery query, CancellationToken ct) =>
        (await queries.ListAsync(new HelpdeskRequestsQuery(query.Search, query.Type, query.Status?.ToString(),
            query.CreatedFromUtc, query.CreatedToUtc, query.After, query.Limit, query.RequestedByUserId)
        { Statuses = query.Statuses, Sort = query.Sort }, ct)).ToActionResult(this);

    [HttpGet("requests/{id:guid}")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType<HelpdeskRequestDetailResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken ct) =>
        (await queries.GetAsync(id, ct)).ToActionResult(this);

    [HttpPost("requests")]
    [HasPermission(Permissions.Helpdesk.Request)]
    [Consumes("multipart/form-data")]
    [HelpdeskUploadSlot]
    [RequestSizeLimit(HelpdeskUploadSlotAttribute.MaxMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = HelpdeskUploadSlotAttribute.MaxMultipartBytes)]
    [IdempotencyDurable(RememberMalformedMultipart = true)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<HelpdeskCreatedResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Create([FromForm] CreateHelpdeskRequestHttpRequest request, CancellationToken ct) =>
        (await requests.CreateAsync(new CreateHelpdeskRequest(request.Type, request.Title, request.Description, request.Visibility,
            request.LastTraceId, request.VideoGrantId, Request.Form[nameof(request.VideoGrantId)].Count), request.Screen, request.ScreenPath,
            [.. Request.Form.Files.Select(part => new HelpdeskCapture(part.Name, part.FileName, part.ContentType, part.Length, part.OpenReadStream))],
            ct)).ToReferencedResult(this);

    [HttpPost("requests/{id:guid}/captures/{fileId:guid}/playback")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public Task<IActionResult> Playback([FromRoute] Guid id, [FromRoute] Guid fileId, CancellationToken ct) =>
        this.IssueVideoAsync(playback, id, fileId, HelpdeskVideoResults.Lifetime, ct);

    [HttpGet("requests/{id:guid}/captures/{fileId:guid}")]
    [HasAnyPermission(Permissions.Helpdesk.Request, Permissions.Helpdesk.ReadAll)]
    [ProducesResponseType<byte[]>(200, "image/jpeg", "image/png", "video/mp4")]
    [ProducesResponseType<byte[]>(206, "video/mp4")]
    [ProducesProblem(416)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Capture([FromRoute] Guid id, [FromRoute] Guid fileId, [FromQuery] StoredFileVariant? variant,
        CancellationToken ct) =>
        this.HasVideoProof(variant)
            ? await this.OpenVideoAsync(playback, id, fileId, ct)
            : (await files.OpenAsync(HelpdeskCapture.Use, new(fileId, id), variant ?? StoredFileVariant.Content, ct)).ToFileResult(this);
}
