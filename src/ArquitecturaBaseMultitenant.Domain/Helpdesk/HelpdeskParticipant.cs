using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Participación del autor o de quien se suma en «Míos», limitada a un período de membresía.</summary>
public sealed class HelpdeskParticipant : ITenantOwned, IVersioned
{
    private HelpdeskParticipant() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PeriodId { get; private set; }
    public long SeenRevision { get; private set; }
    public DateTime? MutedUntilUtc { get; private set; }
    public uint Version { get; private set; }

    /// <summary>El silencio afecta solo los avisos salientes del participante, sin avanzar su acuse de lectura.</summary>
    public void SetMute(DateTime? untilUtc)
    {
        if (untilUtc is { Kind: not DateTimeKind.Utc })
            throw new ArgumentException("Expected a UTC instant.", nameof(untilUtc));
        MutedUntilUtc = untilUtc is { } until ? StoredInstant.Truncate(until) : null;
    }

    /// <summary>El servicio valida período, pedido y comprobante antes de avanzar. Otra pestaña no retrocede el acuse.</summary>
    public bool MarkSeen(long revision)
    {
        if (revision <= SeenRevision) return false;
        SeenRevision = revision;
        return true;
    }

    public static HelpdeskParticipant ForAuthor(HelpdeskRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.AuthorId is not { } userId || request.AuthorPeriodId is not { } periodId)
            throw new InvalidOperationException("The request has no member author.");

        return new HelpdeskParticipant { RequestId = request.Id, UserId = userId, PeriodId = periodId };
    }

    /// <summary>El servicio ya autorizó la adhesión bajo bloqueo. Las novedades anteriores no se heredan.</summary>
    public static HelpdeskParticipant ForFollower(HelpdeskRequest request, Guid userId, Guid periodId)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (userId == Guid.Empty || periodId == Guid.Empty || request.Visibility != HelpdeskVisibility.Shared
            || request.Status is not (HelpdeskRequestStatus.Received or HelpdeskRequestStatus.InProgress)
            || request.AuthorId == userId && request.AuthorPeriodId == periodId)
            throw new InvalidOperationException("Expected an eligible follower of an open shared request.");

        return new HelpdeskParticipant
        {
            RequestId = request.Id,
            UserId = userId,
            PeriodId = periodId,
            SeenRevision = request.ConversationRevision,
        };
    }
}
