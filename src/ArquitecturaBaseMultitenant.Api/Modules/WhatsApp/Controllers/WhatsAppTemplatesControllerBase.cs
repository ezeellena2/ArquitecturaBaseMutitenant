using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// Las acciones de las plantillas, iguales en la organización y en Plataforma; cada derivada declara ruta, acceso, permiso
/// y su listado, porque Plataforma también filtra por grupo.
/// </summary>
[ApiController]
public abstract class WhatsAppTemplatesControllerBase(IWhatsAppTemplateService service) : ControllerBase
{
    /// <summary>El listado ya armado por la derivada, con su consulta.</summary>
    protected async Task<IActionResult> ListTemplatesAsync(WhatsAppTemplateListRequest request, CancellationToken cancellationToken) =>
        (await service.ListAsync(request, cancellationToken)).ToActionResult(this);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<WhatsAppTemplateResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid id, CancellationToken cancellationToken) =>
        (await service.GetAsync(id, cancellationToken)).ToActionResult(this);

    [HttpPost]
    [Idempotent]
    [ProducesResponseType<WhatsAppTemplateResponse>(201)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(422)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> Create([FromBody] CreateWhatsAppTemplateHttpRequest request, CancellationToken cancellationToken) =>
        (await service.CreateAsync(new CreateWhatsAppTemplateRequest(request.Name, request.Category, request.Language, request.Body, request.Variables)
        {
            HeaderFormat = request.HeaderFormat,
        }, cancellationToken))
        .ToCreatedResult(this, nameof(Get), template => new { id = template.Id });

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Delete([FromRoute] Guid id, [FromQuery] WhatsAppVersionHttpQuery query, CancellationToken cancellationToken) =>
        (await service.DeleteAsync(id, new DeleteWhatsAppTemplateRequest(query.Version), cancellationToken)).ToActionResult(this);
}
