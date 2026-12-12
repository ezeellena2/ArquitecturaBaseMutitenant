using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Models.Common;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// Las bandejas de WhatsApp de una organización (Clientes e Internos), que suman los formularios publicados para mandar desde el chat
/// (E14, K1 y B8). Plataforma no la hereda: las consultas a Plataforma no mandan formularios.
/// </summary>
public abstract class OrganizationWhatsAppConversationsControllerBase(
    IWhatsAppConversationService service,
    IWhatsAppFormSendService formSendService,
    IWhatsAppChatFileReadService files,
    IWhatsAppChatUploadService uploads,
    IWhatsAppAttentionService attention,
    IWhatsAppAssistantActionReadService actions,
    IWhatsAppSuggestionService suggestions)
    : WhatsAppConversationsControllerBase(service, files, uploads)
{
    [HttpGet("conversations/{id:guid}/forms")]
    [ProducesResponseType<WhatsAppSendableFormsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> ListForms([FromRoute] Guid id, [FromQuery] WhatsAppPagedHttpQuery query,
        CancellationToken cancellationToken) =>
        (await formSendService.ListFormsAsync(RequiredInbox, id, new WhatsAppSendableFormListRequest
        {
            Page = query.Page ?? PagedRequest.DefaultPage,
            PageSize = query.PageSize ?? PagedRequest.DefaultPageSize,
            Search = query.Search,
        }, cancellationToken)).ToActionResult(this);

    [HttpPost("conversations/{id:guid}/forms")]
    [Idempotent]
    [ProducesResponseType<SendWhatsAppFormResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SendForm([FromRoute] Guid id, [FromBody] SendWhatsAppFormHttpRequest request,
        CancellationToken cancellationToken) =>
        (await formSendService.SendFormAsync(
            RequiredInbox,
            id,
            new SendWhatsAppFormRequest(request.DefinitionId, request.VersionId, request.Text),
            cancellationToken)).ToAcceptedResult(this);

    [HttpPost("conversations/{id:guid}/assistant-mode")]
    [FeatureGate("assistant")]
    [HasPermission(Permissions.WhatsApp.Manage)]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    [ResponseVersion("Version")]
    public async Task<IActionResult> SetAssistantMode([FromRoute] Guid id, [FromBody] UpdateWhatsAppPinHttpRequest request,
        CancellationToken ct) => (await attention.SwitchToAssistantAsync(RequiredInbox, id, request.Pinned, request.Version, ct)).ToActionResult(this);

    [HttpPost("conversations/{id:guid}/pin")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion("Version")]
    public async Task<IActionResult> PinConversation([FromRoute] Guid id, [FromBody] UpdateWhatsAppPinHttpRequest request,
        CancellationToken ct) => (await attention.PinAsync(RequiredInbox, id, request.Pinned, request.Version, ct)).ToActionResult(this);

    [HttpPost("conversations/{id:guid}/resolve")]
    [ProducesResponseType<VersionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    [ResponseVersion("Version")]
    public async Task<IActionResult> ResolveConversation([FromRoute] Guid id, [FromBody] ConversationVersionHttpRequest request,
        CancellationToken ct) => (await attention.ResolveAsync(RequiredInbox, id, request.Version, ct)).ToActionResult(this);

    [HttpGet("conversations/{id:guid}/actions/{actionId:guid}")]
    [ProducesResponseType<WhatsAppAssistantActionResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAssistantAction([FromRoute] Guid id, [FromRoute] Guid actionId, CancellationToken ct) =>
        (await actions.GetAsync(RequiredInbox, id, actionId, ct)).ToActionResult(this, action =>
            new WhatsAppAssistantActionResponse(action.CaseName, action.Kind, action.Why, action.Used, action.Text, action.CreatedAtUtc));

    [HttpPost("conversations/{id:guid}/suggestions/{suggestionId:guid}/send")]
    [Idempotent]
    [ProducesResponseType(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    public async Task<IActionResult> SendAssistantSuggestion([FromRoute] Guid id, [FromRoute] Guid suggestionId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] SendWhatsAppSuggestionHttpRequest? request, CancellationToken ct)
    {
        Result sent = await suggestions.SendAsync(RequiredInbox, id, suggestionId, request?.FieldIds, ct);
        return sent.ToAcceptedResult(this);
    }

    [HttpPost("conversations/{id:guid}/suggestions/{suggestionId:guid}/dismiss")]
    [ProducesResponseType(204)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> DismissAssistantSuggestion([FromRoute] Guid id, [FromRoute] Guid suggestionId, CancellationToken ct) =>
        (await suggestions.DismissAsync(RequiredInbox, id, suggestionId, ct)).ToActionResult(this);

    private WhatsAppInbox RequiredInbox => Inbox ?? throw new InvalidOperationException("The organization inbox is required.");
}
