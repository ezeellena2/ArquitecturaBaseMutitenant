using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>
/// «Tu Asistente por WhatsApp» en Mi cuenta, para la organización de la sesión. Cada persona decide solo sobre sus teléfonos, por
/// eso no declara un permiso: el servicio responde con la caja apagada a quien no puede usar el Asistente.
/// </summary>
[ApiController]
[Route("api/me/whatsapp/assistant")]
[Tags("WhatsApp Business account")]
[Access(Access.Business)]
[FeatureGate(WhatsAppFeature.Key)]
public sealed class WhatsAppAssistantConsentController(IWhatsAppAssistantConsentService service,
    IWhatsAppAssistantConsentReadService states) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<WhatsAppAssistantConsentResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken) =>
        (await states.GetOwnAsync(cancellationToken)).ToActionResult(this);

    [HttpPut]
    [ProducesResponseType<WhatsAppAssistantConsentResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromBody] UpdateWhatsAppAssistantPhoneHttpRequest request, CancellationToken cancellationToken)
    {
        var saved = await service.UpdatePhoneAsync(
            new UpdateWhatsAppAssistantPhoneRequest(request.PhoneId, request.Allowed, request.NoticeVersion), cancellationToken);
        return saved.IsFailure ? saved.ToActionResult(this) : (await states.GetOwnAsync(cancellationToken)).ToActionResult(this);
    }
}
