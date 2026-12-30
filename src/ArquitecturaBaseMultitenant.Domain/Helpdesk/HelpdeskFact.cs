using ArquitecturaBaseMultitenant.Domain.Common;

namespace ArquitecturaBaseMultitenant.Domain.Helpdesk;

/// <summary>Distingue qué cambió para agrupar los avisos de un mismo episodio sin incluir el texto.</summary>
public enum HelpdeskFactKind { Reply, Resolution, Reopening }

/// <summary>Una novedad sin texto privado. El origen identifica el cambio incluso si se relee el historial completo.</summary>
public sealed class HelpdeskFact : Entity, ITenantOwned, IGrowsWithoutBound
{
    private HelpdeskFact() { }

    public Guid TenantId { get; private set; }
    public Guid RequestId { get; private set; }
    public Guid Episode { get; private set; }
    public HelpdeskFactKind Kind { get; private set; }
    public string SourceId { get; private set; } = string.Empty;
    public long Revision { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public DateTime? WithdrawnAtUtc { get; private set; }

    internal static HelpdeskFact Create(HelpdeskRequest request, HelpdeskFactKind kind, string sourceId,
        DateTime occurredAtUtc) => new()
        {
            RequestId = request.Id,
            Episode = request.Episode,
            Kind = kind,
            SourceId = sourceId,
            Revision = request.ConversationRevision,
            OccurredAtUtc = StoredInstant.Truncate(occurredAtUtc),
        };

    public bool Withdraw(DateTime nowUtc)
    {
        if (Kind != HelpdeskFactKind.Reply || WithdrawnAtUtc is not null || nowUtc.Kind != DateTimeKind.Utc) return false;
        WithdrawnAtUtc = StoredInstant.Truncate(nowUtc);
        return true;
    }
}
