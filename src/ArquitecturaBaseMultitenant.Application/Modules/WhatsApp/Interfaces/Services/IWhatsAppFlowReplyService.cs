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
    public override string ToString() => nameof(WhatsAppPendingFlowCapture);
}

/// <summary>Salida de reclamar y validar una respuesta <c>interactive.nfm_reply</c> en WhatsApp (E14, §6.7).</summary>
public sealed record WhatsAppFlowReplyClaimResult(WhatsAppPendingFlowCapture? PendingCapture)
{
    public static WhatsAppFlowReplyClaimResult NoOp { get; } = new((WhatsAppPendingFlowCapture?)null);

    public static WhatsAppFlowReplyClaimResult Immediate() => NoOp;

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

    Task<Result> FailAsync(WhatsAppInboundClaim claim, CancellationToken ct);

    Task<Result<IReadOnlyList<Guid>>> ListOrganizationsWithExpiredOffersAsync(CancellationToken ct);

    Task<Result<int>> ClearExpiredOffersAsync(CancellationToken ct);
}
