using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;
using Microsoft.FeatureManagement;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

[ApiController]
[Route("api/organization/whatsapp")]
[Tags("WhatsApp Organization")]
[Access(Access.Business)]
[FeatureGate(RequirementType.All, WhatsAppFeature.Key, "assistant")]
[HasPermission(Permissions.WhatsApp.Manage)]
public sealed class OrganizationWhatsAppAssistantController(IWhatsAppAgentDirectoryService directory, IWhatsAppAttentionService attention) : ControllerBase
{
    [HttpGet("assistant/agents")]
    [ProducesResponseType<PagedResult<WhatsAppAgentListItemResponse>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListAgents([FromQuery] WhatsAppAgentListHttpQuery query, CancellationToken ct) =>
        (await directory.ListAsync(query.ToRequest(), ct)).ToActionResult(this);

    [HttpGet("assistant/agents/filter-counts")]
    [ProducesResponseType<WhatsAppAgentFilterCountsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAgentFilterCounts([FromQuery] string? search, CancellationToken ct) =>
        (await directory.CountAsync(search, ct)).ToActionResult(this);

    [HttpPost("assistant/agents")]
    [IdempotencyDurable]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [ProducesResponseType<WhatsAppAgentDetailResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> CreateAgent([FromBody] CreateWhatsAppAgentHttpRequest request, CancellationToken ct) =>
        (await directory.CreateAsync(request.Name, ct)).ToReferencedResult(this);

    [HttpGet("assistant/agents/{id:guid}")]
    [ProducesResponseType<WhatsAppAgentDetailResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAgent([FromRoute] Guid id, CancellationToken ct) =>
        (await directory.GetAsync(id, ct)).ToActionResult(this);

    [HttpPut("assistant/agents/{id:guid}")]
    [ProducesResponseType<ConversationAgentSavedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion(nameof(ConversationAgentSavedResponse.Version))]
    public async Task<IActionResult> SaveAgent([FromRoute] Guid id, [FromBody] SaveWhatsAppAgentHttpRequest request, CancellationToken ct) =>
        (await directory.SaveAsync(id, new ConversationAgentConfig(request.Profile, request.Cases ?? [], request.Limits, request.Version,
            request.Knowledge, request.KnowledgeVersion), ct)).ToActionResult(this, saved => new ConversationAgentSavedResponse(saved.Version, saved.KnowledgeVersion));

    [HttpPost("assistant/agents/{id:guid}/deactivation")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion(nameof(VersionResponse.Version))]
    public async Task<IActionResult> DeactivateAgent([FromRoute] Guid id, [FromBody] ConversationVersionHttpRequest request, CancellationToken ct) =>
        (await directory.SetActiveAsync(id, false, request.Version, ct)).ToActionResult(this);

    [HttpPost("assistant/agents/{id:guid}/reactivation")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion(nameof(VersionResponse.Version))]
    public async Task<IActionResult> ReactivateAgent([FromRoute] Guid id, [FromBody] ConversationVersionHttpRequest request, CancellationToken ct) =>
        (await directory.SetActiveAsync(id, true, request.Version, ct)).ToActionResult(this);

    [HttpPost("assistant/agents/{id:guid}/test")]
    [RateLimit(RateLimitProfile.AssistantConversation)]
    [ProducesResponseType<ConversationAgentTestResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> TestAgent([FromRoute] Guid id, [FromBody] TestWhatsAppAgentHttpRequest request, CancellationToken ct) =>
        (await directory.TestAsync(id, request.Inbox, request.Messages ?? [], ct)).ToActionResult(this, result => new ConversationAgentTestResponse(result.Actions));

    [HttpGet("assistant/agent/form-options")]
    [ProducesResponseType<PagedResult<StructuredOfferFormOption>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListAgentFormOptions([FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] string? search, CancellationToken ct) =>
        (await attention.ListAgentFormOptionsAsync(new ConversationAgentFormOptionsRequest
        {
            Page = page ?? PagedRequest.DefaultPage,
            PageSize = pageSize ?? PagedRequest.DefaultPageSize,
            Search = search,
        }, ct)).ToActionResult(this);

    [HttpGet("attention")]
    [ProducesResponseType<WhatsAppAttentionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAttention(CancellationToken ct) =>
        (await attention.GetAsync(ct)).ToActionResult(this, ToResponse);

    [HttpPut("attention")]
    [ProducesResponseType<WhatsAppAttentionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SaveAttention([FromBody] UpdateWhatsAppAttentionHttpRequest request, CancellationToken ct) =>
        (await attention.SaveAsync(new WhatsAppAttentionSettings(ToSettings(request.Customers), ToSettings(request.Internal)), ct))
        .ToActionResult(this, ToResponse);

    private static WhatsAppInboxAttentionSettings ToSettings(WhatsAppInboxAttentionResponse inbox) =>
        new(inbox.Mode, inbox.ReturnRule, inbox.IdleMinutes, inbox.Version);

    private static WhatsAppAttentionResponse ToResponse(WhatsAppAttentionSettings settings) =>
        new(ToInboxResponse(settings.Customers), ToInboxResponse(settings.Internal));

    private static WhatsAppInboxAttentionResponse ToInboxResponse(WhatsAppInboxAttentionSettings inbox) =>
        new(inbox.Mode, inbox.ReturnRule, inbox.IdleMinutes, inbox.Version);
}
