using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

[ApiController]
[Route("api/organization/whatsapp")]
[Tags("WhatsApp Organization")]
[Access(Access.Business)]
[FeatureGate(RequirementType.All, WhatsAppFeature.Key, "assistant")]
[HasPermission(Permissions.WhatsApp.Manage)]
public sealed class OrganizationWhatsAppAssistantController(IConversationAgentReader agent, IConversationAgentSettings settings,
    IWhatsAppAttentionService attention) : ControllerBase
{
    [HttpGet("assistant/agent")]
    [ProducesResponseType<ConversationAgentResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAgent(CancellationToken ct) =>
        (await agent.GetAsync(ct)).ToActionResult(this, config => new ConversationAgentResponse(config.Profile, config.Cases,
            config.Limits, config.Version, config.Knowledge, config.KnowledgeVersion, config.ConversationQuota)
        {
            Maximums = config.Maximums,
        });

    [HttpGet("assistant/agent/form-options")]
    [ProducesResponseType<PagedResult<StructuredOfferFormOption>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListAgentFormOptions([FromQuery] int? page, [FromQuery] int? pageSize,
        [FromQuery] string? search, CancellationToken ct) =>
        (await settings.ListOfferFormOptionsAsync(new ConversationAgentFormOptionsRequest
        {
            Page = page ?? PagedRequest.DefaultPage,
            PageSize = pageSize ?? PagedRequest.DefaultPageSize,
            Search = search,
        }, ct)).ToActionResult(this);

    [HttpPut("assistant/agent")]
    [ProducesResponseType<ConversationAgentSavedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SaveAgent([FromBody] SaveWhatsAppAgentHttpRequest request, CancellationToken ct) =>
        (await settings.SaveAsync(new ConversationAgentConfig(request.Profile, request.Cases ?? [], request.Limits, request.Version,
            request.Knowledge, request.KnowledgeVersion), ct)).ToActionResult(this,
            saved => new ConversationAgentSavedResponse(saved.Version, saved.KnowledgeVersion));

    [HttpPost("assistant/agent/test")]
    [RateLimit(RateLimitProfile.AssistantConversation)]
    [ProducesResponseType<ConversationAgentTestResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> TestAgent([FromBody] TestWhatsAppAgentHttpRequest request, CancellationToken ct) =>
        (await attention.TestAgentAsync(request.Inbox, request.Messages ?? [], ct))
        .ToActionResult(this, result => new ConversationAgentTestResponse(result.Actions));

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
    public async Task<IActionResult> SaveAttention([FromBody] WhatsAppAttentionResponse request, CancellationToken ct) =>
        (await attention.SaveAsync(new WhatsAppAttentionSettings(ToSettings(request.Customers), ToSettings(request.Internal)), ct))
        .ToActionResult(this, ToResponse);

    private static WhatsAppInboxAttentionSettings ToSettings(WhatsAppInboxAttentionResponse inbox) =>
        new(inbox.Mode, inbox.ReturnRule, inbox.IdleMinutes, inbox.Version);

    private static WhatsAppAttentionResponse ToResponse(WhatsAppAttentionSettings settings) =>
        new(ToInboxResponse(settings.Customers), ToInboxResponse(settings.Internal));

    private static WhatsAppInboxAttentionResponse ToInboxResponse(WhatsAppInboxAttentionSettings inbox) =>
        new(inbox.Mode, inbox.ReturnRule, inbox.IdleMinutes, inbox.Version);
}
