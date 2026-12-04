using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// Las bandejas de WhatsApp de una organización (Clientes e Internos), que suman los formularios publicados para mandar desde el chat
/// (E14, K1; 501 hasta la B8). Plataforma no la hereda: las consultas a Plataforma no mandan formularios.
/// </summary>
public abstract class OrganizationWhatsAppConversationsControllerBase(IWhatsAppConversationService service)
    : WhatsAppConversationsControllerBase(service)
{
    [HttpGet("conversations/{id:guid}/forms")]
    [ProducesResponseType<WhatsAppSendableFormsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    [ProducesProblem(501)]
    public IActionResult ListForms([FromRoute] Guid id, [FromQuery] WhatsAppPagedHttpQuery query) => Pending();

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
    [ProducesProblem(501)]
    public IActionResult SendForm([FromRoute] Guid id, [FromBody] SendWhatsAppFormHttpRequest request) => Pending();

    private IActionResult Pending() => Result.Failure(ContractErrors.NotImplemented).ToActionResult(this);
}
