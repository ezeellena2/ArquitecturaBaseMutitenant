using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Preferencias de aviso propias y silencio de un pedido en el que participa la persona.</summary>
[ApiController]
[Route("api/organization/helpdesk")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Business)]
[FeatureGate(HelpdeskFeature.Key)]
[HasPermission(Permissions.Helpdesk.Request)]
public sealed class HelpdeskNoticeSettingsController(IHelpdeskNoticeSettingsService settings) : ControllerBase
{
    [HttpGet("notice-preferences")]
    [ProducesResponseType<HelpdeskNoticePreferencesResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get([FromQuery] Guid? requestId, CancellationToken ct) =>
        (await settings.GetAsync(requestId, ct)).ToActionResult(this);

    [HttpPut("notice-preferences")]
    [ResponseVersion(nameof(HelpdeskNoticePreferencesResponse.Version))]
    [ProducesResponseType<HelpdeskNoticePreferencesResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromBody] UpdateHelpdeskNoticePreferencesHttpRequest body, CancellationToken ct) =>
        (await settings.UpdateAsync(new UpdateHelpdeskNoticePreferencesRequest(
            body.Reply, body.Resolution, body.Reopening, body.Version), ct)).ToActionResult(this);

    [HttpPut("requests/{id:guid}/mute")]
    [ProducesResponseType(204)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Mute([FromRoute] Guid id, [FromBody] MuteHelpdeskHttpRequest body, CancellationToken ct) =>
        (await settings.MuteAsync(id, new MuteHelpdeskRequest(body.UntilUtc, body.Version), ct)).ToActionResult(this);
}
