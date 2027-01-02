using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.WhatsApp.Controllers;

/// <summary>Desde la ficha de un usuario: desde qué teléfonos puede preguntar y cortárselo, sin darlo de baja. Nunca permitirlo por él.</summary>
[ApiController]
[Route("api/organization/whatsapp/members/{memberId:guid}/assistant")]
[Tags("WhatsApp Business members")]
[Access(Access.Business)]
[FeatureGate(WhatsAppFeature.Key)]
[HasPermission(Permissions.Users.Manage)]
public sealed class OrganizationWhatsAppMembersController(IWhatsAppAssistantConsentService service,
    IWhatsAppAssistantConsentReadService states) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<WhatsAppMemberAssistantResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromRoute] Guid memberId, CancellationToken cancellationToken) =>
        (await states.GetMemberAsync(memberId, cancellationToken)).ToActionResult(this);

    [HttpDelete]
    [ProducesResponseType(204)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Revoke([FromRoute] Guid memberId, CancellationToken cancellationToken) =>
        (await service.RevokeMemberAsync(memberId, cancellationToken)).ToActionResult(this);
}
