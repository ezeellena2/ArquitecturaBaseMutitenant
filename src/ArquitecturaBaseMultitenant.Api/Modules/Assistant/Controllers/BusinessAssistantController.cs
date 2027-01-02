using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.AspNetCore.Mvc;
using Microsoft.FeatureManagement.Mvc;

namespace ArquitecturaBaseMultitenant.Api.Modules.Assistant.Controllers;

/// <summary>Expone el chat y el catálogo del Asistente para el acceso de organización.</summary>
[Route("api/organization/assistant")]
[Tags("Assistant Business")]
[Access(Access.Business)]
[FeatureGate("assistant")]
[HasPermission(Permissions.Assistant.Use)]
public sealed class BusinessAssistantController(IAssistantConversationService service, IAssistantAttachmentService attachments, IAssistantExportService exports,
    IAssistantCapabilityCatalogService catalog,
    IAssistantProposalService proposals, IAssistantReportService reports, IAssistantAudioService audio)
    : AssistantProposalControllerBase(service, attachments, exports, catalog, proposals, reports)
{
    [HttpPost("audio")]
    [AssistantUploadSlot]
    [RequestSizeLimit(AssistantUploadSlotAttribute.MaxAudioMultipartBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AssistantUploadSlotAttribute.MaxAudioMultipartBytes)]
    [IdempotencyDurable(RememberMalformedMultipart = true)]
    [Idempotent(Mode = IdempotencyMode.DurableReference)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<AssistantAudioAcceptedResponse>(202)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(413)]
    [ProducesProblem(422)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    public async Task<IActionResult> UploadAudio([FromForm] AssistantAudioUploadHttpRequest request, CancellationToken ct)
    {
        await using var content = request.File?.OpenReadStream();
        return AssistantReferenceResults.ToReferencedResult(
            await audio.UploadAsync(new AssistantAudioUploadRequest(request.RequestId, content, request.File?.Length), ct), this);
    }

    [HttpGet("audio/{requestId:guid}")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<AssistantAudioStatusResponse>(200)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetAudio([FromRoute] Guid requestId, CancellationToken ct) =>
        (await audio.GetAsync(requestId, ct)).ToActionResult(this);

    [HttpGet("audio/{requestId:guid}/file")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [ProducesResponseType<byte[]>(200, "audio/webm", "audio/mp4")]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> DownloadAudio([FromRoute] Guid requestId, CancellationToken ct) =>
        (await audio.DownloadAsync(requestId, ct)).ToFileResult(this);
}
