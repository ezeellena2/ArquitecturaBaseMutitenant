using ArquitecturaBaseMultitenant.Application.Models.Retention;
using ArquitecturaBaseMultitenant.Application.Models.StructuredData;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Domain.Results;

namespace ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Services;

/// <summary>Fase lista para capturar fuera de la UoW de WhatsApp (E14, §6.7 y T5).</summary>
public sealed record WhatsAppPendingFlowCapture(
    WhatsAppInboundClaim Claim,
    Guid OrganizationId,
    Guid SessionId,
    Guid ConversationId,
    Guid ChatMessageId,
    DateTime OccurredAtUtc,
    Guid? OriginalUserId,
    StructuredRecordCapture Capture)
{
    public WhatsAppPendingFlowFiles? Files { get; init; }

    public override string ToString() => nameof(WhatsAppPendingFlowCapture);
}

/// <summary>El trabajo de archivos sale del reclamo con su lease vigente y sin transportar el token de Meta.</summary>
public sealed record WhatsAppPendingFlowFiles(Guid ChannelId, string PhoneNumberId, DateTime LeaseUntilUtc, int MaxFileBytes,
    IReadOnlyList<WhatsAppFlowFileReference> Items, bool IsResume)
{
    public StructuredRecordFileFingerprint[] Fingerprints() =>
        [.. Items.Select(value => new StructuredRecordFileFingerprint(value.FieldId, value.Position, value.Sha256, value.FileName))];

    public override string ToString() => nameof(WhatsAppPendingFlowFiles);
}

/// <summary>Salida de reclamar y validar una respuesta <c>interactive.nfm_reply</c> en WhatsApp (E14, §6.7).</summary>
public sealed record WhatsAppFlowReplyClaimResult(WhatsAppPendingFlowCapture? PendingCapture)
{
    public static WhatsAppFlowReplyClaimResult NoOp { get; } = new((WhatsAppPendingFlowCapture?)null);

    /// <summary>La respuesta se cerró en el mismo reclamo: rechazada, vencida o sin reconocer.</summary>
    public static WhatsAppFlowReplyClaimResult Immediate() => new((WhatsAppPendingFlowCapture?)null) { IsClosed = true };

    /// <summary>Si la respuesta ya salió de la cola.</summary>
    public bool IsClosed { get; private init; }

    public static WhatsAppFlowReplyClaimResult Deferred() => NoOp;

    public static WhatsAppFlowReplyClaimResult ReadyToCapture(WhatsAppPendingFlowCapture pending) => new(pending);

    public override string ToString() => nameof(WhatsAppFlowReplyClaimResult);
}

/// <summary>
/// Fases separadas para recibir y cerrar una respuesta <c>interactive.nfm_reply</c> sin pasar por el bot y con una única UoW por fase
/// (E14, §6.7, §16, T5 y ADR 0060).
/// </summary>
public interface IWhatsAppFlowReplyService
{
    Task<Result<WhatsAppFlowReplyClaimResult>> ClaimAsync(WhatsAppInboundClaim claim, CancellationToken ct);

    Task<Result> CompleteAsync(WhatsAppPendingFlowCapture pending, Result<StructuredRecordReceipt> captureResult, CancellationToken ct);

    Task<Result> FailAsync(WhatsAppInboundClaim claim, CancellationToken ct, Error? error = null);

    Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredOffersAsync(CancellationToken ct);

    Task<Result<RetentionBatch>> ClearExpiredOffersAsync(RetentionCursor? after, CancellationToken ct);
}
