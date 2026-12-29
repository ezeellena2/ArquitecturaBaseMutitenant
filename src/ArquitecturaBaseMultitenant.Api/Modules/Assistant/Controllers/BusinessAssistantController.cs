using ArquitecturaBaseMultitenant.Api.Authorization;
using ArquitecturaBaseMultitenant.Api.ErrorHandling;
using ArquitecturaBaseMultitenant.Api.Files;
using ArquitecturaBaseMultitenant.Api.Idempotency;
using ArquitecturaBaseMultitenant.Api.Modules.Assistant.Contracts;
using ArquitecturaBaseMultitenant.Api.OpenApi;
using ArquitecturaBaseMultitenant.Api.RateLimiting;
using ArquitecturaBaseMultitenant.Api.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Modules.Assistant.Models;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Settings;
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
    IAssistantProposalService proposals, IAssistantReportService reports, IAssistantAudioService audio) : AssistantControllerBase(service, attachments, exports, catalog)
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

    /// <summary>La propuesta de quien pide, con su estado calculado al leer (ADR 0068 §9).</summary>
    [HttpGet("proposals/{proposalId:guid}")]
    [ProducesResponseType<AssistantProposalResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetProposal([FromRoute] Guid proposalId, CancellationToken cancellationToken) =>
        (await proposals.GetAsync(proposalId, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// La clave del intento de guardar (ADR 0068 §10). Sin <c>[Idempotent]</c>: es idempotente por naturaleza, porque repetirlo
    /// devuelve la misma clave mientras ese intento no termine en 4xx, y responde 200 sin crear nada.
    /// </summary>
    [HttpPost("proposals/{proposalId:guid}/attempts")]
    [ProducesResponseType<AssistantProposalAttemptResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> AttemptProposal([FromRoute] Guid proposalId, [FromBody] AssistantProposalAttemptHttpRequest request,
        CancellationToken cancellationToken) =>
        (await proposals.AttemptAsync(proposalId, cancellationToken)).ToActionResult(this);

    /// <summary>
    /// La pantalla guardó: el servidor lo comprueba y la marca aplicada (ADR 0068 §10). Al editar, la versión del cuerpo es la
    /// nueva del registro, la que devuelve <c>target.version</c>.
    /// </summary>
    [HttpPost("proposals/{proposalId:guid}/applied")]
    [ResponseVersion("Target.Version")]
    [ProducesResponseType<AssistantProposalResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> AppliedProposal([FromRoute] Guid proposalId, [FromBody] AssistantProposalAppliedHttpRequest request,
        CancellationToken cancellationToken) =>
        (await proposals.AppliedAsync(proposalId, new AssistantProposalAppliedRequest(request.Version), cancellationToken)).ToActionResult(this);

    /// <summary>
    /// El reporte de un mensaje de quien pide (ADR 0074, pilar 2), calculado ahora con sus permisos: las primeras 20 filas y el
    /// total, o <c>unavailable</c> con el motivo. Pide además el permiso vivo del dataset, que mide el servicio.
    /// </summary>
    [HttpGet("reports/{reportId:guid}")]
    [ProducesResponseType<AssistantReportResponse>(200)]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(500)]
    public async Task<IActionResult> GetReport([FromRoute] Guid reportId, CancellationToken cancellationToken) =>
        (await reports.GetAsync(reportId, cancellationToken)).ToActionResult(this);

    /// <summary>La planilla del reporte, en xlsx o csv, con todas sus filas hasta el tope de la descarga.</summary>
    [HttpPost("reports/{reportId:guid}/export")]
    [RateLimit(RateLimitProfile.AssistantConversation)]
    [ProducesResponseType<byte[]>(200, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "text/csv")]
    [ProducesProblem(400)]
    [ProducesProblem(401)]
    [ProducesProblem(403)]
    [ProducesProblem(404)]
    [ProducesProblem(409)]
    [ProducesProblem(429)]
    [ProducesProblem(500)]
    [ProducesProblem(503)]
    public async Task<IActionResult> ExportReport([FromRoute] Guid reportId, [FromBody] AssistantReportExportHttpRequest request,
        CancellationToken cancellationToken) =>
        (await reports.ExportAsync(reportId, request.Format, cancellationToken)).ToFileResult(this);
}
