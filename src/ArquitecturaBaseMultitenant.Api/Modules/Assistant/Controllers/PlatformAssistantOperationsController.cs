using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Features;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Controllers;

[ApiController]
[Route("api/platform/assistant/operations")]
[Tags("Assistant Platform management")]
[Access(Access.Platform)]
[InstalledModuleRoute(AssistantApiModule.ManagementRoute, InstalledModuleRouteCategory.PlatformManagement)]
[HasPlatformPermission(PlatformPermissions.Assistant.Configure)]
public sealed class PlatformAssistantOperationsController(IAssistantOperationsService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType<AssistantOperationsResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Get(CancellationToken ct) => (await service.GetAsync(ct)).ToActionResult(this);

    [HttpPut]
    [ResponseVersion(nameof(AssistantOperationsResponse.Version))]
    [AssistantNewKeyRateLimit]
    [ProducesResponseType<AssistantOperationsResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> Update([FromBody] UpdateAssistantOperationsHttpRequest request, CancellationToken ct) =>
        (await service.UpdateAsync(new UpdateAssistantOperationsRequest
        {
            Version = request.Version,
            AuthoringModelId = request.AuthoringModelId,
            ChannelModelId = request.ChannelModelId,
            DocumentModelId = request.DocumentModelId,
            SpeechModel = request.SpeechModel,
            TurnTimeoutSeconds = request.TurnTimeoutSeconds,
            ProviderTimeoutSeconds = request.ProviderTimeoutSeconds,
            UploadConcurrencyLimit = request.UploadConcurrencyLimit,
            UploadQueueLimit = request.UploadQueueLimit,
            UploadQueuePerOrganization = request.UploadQueuePerOrganization,
            UploadBodyTimeoutSeconds = request.UploadBodyTimeoutSeconds,
            SpeechKeyAction = request.SpeechKeyAction,
            SpeechApiKey = request.SpeechApiKey,
            Reason = request.Reason,
        }, ct)).ToActionResult(this);
}
