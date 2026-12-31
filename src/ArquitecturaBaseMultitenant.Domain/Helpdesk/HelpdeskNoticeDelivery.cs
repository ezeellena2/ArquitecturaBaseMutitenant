using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Un hecho del episodio incluido en un único aviso de esta participación. El recibo queda en el outbox.</summary>
public sealed class HelpdeskNoticeDelivery : ITenantOwned, IGrowsWithoutBound
{
    private HelpdeskNoticeDelivery() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid UserId { get; private set; }
    public Guid PeriodId { get; private set; }
    public Guid FactId { get; private set; }
    public Guid MessageId { get; private set; }

    public static HelpdeskNoticeDelivery For(HelpdeskFact fact, Guid userId, Guid periodId, Guid messageId)
    {
        if (userId == Guid.Empty || periodId == Guid.Empty || messageId == Guid.Empty || fact.Id == Guid.Empty ||
            fact.RequestId == Guid.Empty || fact.WithdrawnAtUtc.HasValue)
            throw new InvalidOperationException("A current fact and recipient are required.");
        return new() { RequestId = fact.RequestId, FactId = fact.Id, UserId = userId, PeriodId = periodId, MessageId = messageId };
    }
}
