using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Capabilities;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Idempotency;
using ArquitecturaBaseMultitenant.Application.Models.Capabilities;
using ArquitecturaBaseMultitenant.Application.Models.Idempotency;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Api.Idempotency;

/// <summary>Comparte la solicitud y el vínculo del intento entre el consumidor y el escritor del mismo alcance de DI.</summary>
internal sealed class IdempotentRequestContext(IHttpContextAccessor? http = null) : IIdempotentRequestContext, IIdempotentRequestScope
{
    private readonly Lock _gate = new();
    private IdempotentRequest? _request;
    private Guid? _reservationId;
    private bool _hasReference;

    public IdempotentRequest? Request
    {
        get => _request;
        internal set
        {
            lock (_gate)
            {
                EnsureReservable();
                _request = value;
                CommittedBinding = null;
            }
        }
    }

    internal Guid? ReservationId
    {
        get => _reservationId;
        set
        {
            lock (_gate)
            {
                EnsureReservable();
                _reservationId = value;
            }
        }
    }

    internal bool HasReference
    {
        get => _hasReference;
        set
        {
            lock (_gate)
            {
                EnsureReservable();
                _hasReference = value;
            }
        }
    }

    internal (string Kind, Guid TargetId)? CommittedBinding { get; private set; }

    (string Kind, Guid TargetId)? IIdempotentRequestScope.CommittedBinding => CommittedBinding;

    public ICapabilityCaller? ActionCaller { get; private set; }

    public (Guid TenantId, Guid OwnerId)? ActionOwner { get; private set; }

    public (Guid TenantId, Guid CredentialId)? UnreservedMcpOwner { get; private set; }

    internal IDisposable EnterUnreservedMcpWrite(ICapabilityCaller caller, Guid tenantId, Guid credentialId)
    {
        if (caller is not { Access: Access.Business, Channel: CapabilityChannel.Mcp }
            || tenantId == Guid.Empty || credentialId == Guid.Empty)
            throw new InvalidOperationException("An MCP write requires its authenticated business owner.");
        lock (_gate)
        {
            EnsureActionAvailable();
            UnreservedMcpOwner = (tenantId, credentialId);
            return new Attempt(this, AttemptKind.UnreservedMcp);
        }
    }

    private void EnsureReservable()
    {
        if (UnreservedMcpOwner is not null)
            throw new InvalidOperationException("An unreserved MCP write cannot acquire a request or receipt.");
    }

    private void EnsureActionAvailable()
    {
        EnsureReservable();
        if (ActionCaller is not null || ActionOwner is not null || Request is not null
            || ReservationId is not null || HasReference || CommittedBinding is not null)
            throw new InvalidOperationException("An action cannot replace an existing caller or receipt.");
    }

    internal IDisposable EnterAction(ICapabilityCaller caller, Guid tenantId, Guid ownerId)
    {
        ArgumentNullException.ThrowIfNull(caller);
        lock (_gate)
        {
            EnsureActionAvailable();
            ActionCaller = caller;
            ActionOwner = (tenantId, ownerId);
            return new Attempt(this, AttemptKind.Action);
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
            return new Attempt(this, AttemptKind.Request);
        }
    }

    private enum AttemptKind { Request, Action, UnreservedMcp }

    private sealed class Attempt(IdempotentRequestContext owner, AttemptKind kind) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            lock (owner._gate)
            {
                if (_disposed) return;
                _disposed = true;
                if (kind == AttemptKind.UnreservedMcp) owner.UnreservedMcpOwner = null;
                else if (kind == AttemptKind.Action)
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

        lock (_gate)
        {
            EnsureReservable();
            CommittedBinding = (kind, targetId);
        }
    }
}
