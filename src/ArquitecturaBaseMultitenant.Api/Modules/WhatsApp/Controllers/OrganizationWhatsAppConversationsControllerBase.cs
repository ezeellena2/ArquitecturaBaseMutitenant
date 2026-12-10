using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Common.Pagination;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// Las bandejas de WhatsApp de una organización (Clientes e Internos), que suman los formularios publicados para mandar desde el chat
/// (E14, K1 y B8). Plataforma no la hereda: las consultas a Plataforma no mandan formularios.
/// </summary>
public abstract class OrganizationWhatsAppConversationsControllerBase(
    IWhatsAppConversationService service,
    IWhatsAppFormSendService formSendService,
    IWhatsAppChatFileReadService files,
    IWhatsAppChatUploadService uploads)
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

    private WhatsAppInbox RequiredInbox => Inbox ?? throw new InvalidOperationException("The organization inbox is required.");
}
