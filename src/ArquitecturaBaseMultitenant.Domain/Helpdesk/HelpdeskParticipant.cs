using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Participación del autor en «Míos», limitada a su período de membresía original.</summary>
public sealed class HelpdeskParticipant : ITenantOwned
{
    private HelpdeskParticipant() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PeriodId { get; private set; }
    public long SeenRevision { get; private set; }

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
}
