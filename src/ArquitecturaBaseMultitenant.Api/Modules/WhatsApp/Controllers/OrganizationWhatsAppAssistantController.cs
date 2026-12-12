using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Conversations;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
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
public sealed class OrganizationWhatsAppAssistantController : ControllerBase
{
    [HttpGet("assistant/agent")]
    [ProducesResponseType<ConversationAgentResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetAgent() =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("assistant/agent/form-options")]
    [ProducesResponseType<PagedResult<StructuredOfferFormOption>>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListAgentFormOptions([FromQuery] int? page, [FromQuery] int? pageSize, [FromQuery] string? search) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("assistant/agent")]
    [ProducesResponseType<ConversationAgentSavedResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult SaveAgent([FromBody] SaveWhatsAppAgentHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPost("assistant/agent/test")]
    [RateLimit(RateLimitProfile.AssistantConversation)]
    [ProducesResponseType<ConversationAgentTestResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    [ProducesProblem(503)]
    public IActionResult TestAgent([FromBody] TestWhatsAppAgentHttpRequest request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpGet("attention")]
    [ProducesResponseType<WhatsAppAttentionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult GetAttention() =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);

    [HttpPut("attention")]
    [ProducesResponseType<WhatsAppAttentionResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult SaveAttention([FromBody] WhatsAppAttentionResponse request) =>
        Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
