using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

/// <summary>Comparte la solicitud y el vínculo del intento entre el consumidor y el escritor del mismo alcance de DI.</summary>
internal sealed class IdempotentRequestContext(IHttpContextAccessor? http = null) : IIdempotentRequestContext, IIdempotentRequestScope
{
    private readonly Lock _gate = new();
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

    (string Kind, Guid TargetId)? IIdempotentRequestScope.CommittedBinding => CommittedBinding;

    public ICapabilityCaller? ActionCaller { get; private set; }

    public (Guid TenantId, Guid OwnerId)? ActionOwner { get; private set; }

    internal IDisposable EnterAction(ICapabilityCaller caller, Guid tenantId, Guid ownerId)
    {
        ArgumentNullException.ThrowIfNull(caller);
        lock (_gate)
        {
            if (ActionCaller is not null || Request is not null || ReservationId is not null || HasReference || CommittedBinding is not null)
                throw new InvalidOperationException("An action cannot replace an existing caller or receipt.");
            ActionCaller = caller;
            ActionOwner = (tenantId, ownerId);
            return new Attempt(this, action: true);
        }
    }

    public IDisposable Enter(IdempotentRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Key == Guid.Empty) throw new ArgumentException("The operation requires a stable key.", nameof(request));
        ArgumentException.ThrowIfNullOrWhiteSpace(request.BodyHash);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Route);
        lock (_gate)
        {
            if (http?.HttpContext is not null || Request is not null || ReservationId is not null || HasReference || CommittedBinding is not null)
                throw new InvalidOperationException("A consumer cannot replace an existing request or receipt.");
            Request = request;
            return new Attempt(this);
        }
    }

    private sealed class Attempt(IdempotentRequestContext owner, bool action = false) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            lock (owner._gate)
            {
                if (_disposed) return;
                _disposed = true;
                if (action)
                {
                    owner.ActionCaller = null;
                    owner.ActionOwner = null;
                }
                else owner.Request = null;
            }
        }
    }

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
