using ArquitecturaBaseMultitenant.Domain.Helpdesk;

namespace ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;

/// <summary>Una lectura parcial solo acredita retiros explícitos. No confirma ausencias ni mueve el corte del pedido.</summary>
public sealed record HelpdeskConversationResult(HelpdeskTicketOutcome Outcome, IReadOnlyList<HelpdeskComment> Comments,
    IReadOnlyList<HelpdeskStatusChange> History, bool Complete)
{
    public override string ToString() => nameof(HelpdeskConversationResult);
}

/// <summary>Solo se conserva el texto público. La marca de una salida propia se acepta de la cuenta de servicio.</summary>
public sealed record HelpdeskComment(string Id, string? Text, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, Guid? MessageId)
{
    public bool JoinReceipt { get; init; }
    public override string ToString() => nameof(HelpdeskComment);
}

public sealed record HelpdeskStatusChange(string Id, HelpdeskRequestStatus Status, DateTime OccurredAtUtc);
