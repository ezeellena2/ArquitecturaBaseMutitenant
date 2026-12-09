using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

internal sealed class IdempotentRequestContext : IIdempotentRequestContext
{
    private IdempotentRequest? _request;

    public IdempotentRequest? Request
    {
        get => _request;
        internal set
        {
            _request = value;
            CommittedBinding = null;
        }
    }
    internal Guid? ReservationId { get; set; }
    internal bool HasReference { get; set; }
    internal (string Kind, Guid TargetId)? CommittedBinding { get; private set; }

    public void CommitBinding(string kind, Guid targetId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(kind);
        if (targetId == Guid.Empty)
        {
            throw new ArgumentException("A target resource ID is required.", nameof(targetId));
        }

        CommittedBinding = (kind, targetId);
    }
}
