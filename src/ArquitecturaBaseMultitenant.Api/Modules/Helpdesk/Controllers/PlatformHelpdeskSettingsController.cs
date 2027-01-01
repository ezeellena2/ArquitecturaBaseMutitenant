using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Helpdesk.Controllers;

/// <summary>Configuración global de Soporte. El cambio requiere versión y motivo.</summary>
[ApiController]
[Route("api/platform/helpdesk/settings")]
[Tags("Soporte")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Access(Access.Platform)]
[InstalledModuleRoute(HelpdeskApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Settings.Manage)]
public sealed class PlatformHelpdeskSettingsController(IHelpdeskSettingsService settings) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<HelpdeskSettingsResponse>(200)]
    [ProducesProblem(409)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        (await settings.GetAsync(ct)).ToActionResult(this);

    [HttpPut]
    [ResponseVersion(nameof(HelpdeskSettingsResponse.Version))]
    [ProducesResponseType<HelpdeskSettingsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromBody] UpdateHelpdeskSettingsHttpRequest request, CancellationToken ct) =>
        (await settings.UpdateAsync(new UpdateHelpdeskSettingsRequest(
            request.RequestsPerHour, request.MaxCaptures, request.MaxCaptureMegabytes, request.ClosedRetentionDays,
            request.InactiveRetentionDays, request.Version, request.Reason, request.ConfirmationDays,
            request.DailyIncidentLimit, request.VideoMaxBytes, request.VideoMaxDurationSeconds, request.VideoGrantsPerHour,
            request.DailyClassificationBudget, request.MonthlyClassificationBudget), ct)).ToActionResult(this);
}
