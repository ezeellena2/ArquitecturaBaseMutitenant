using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Application.Models.Request;
using ArquitecturaBaseMultitenant.Infrastructure.RequestContext;

namespace ArquitecturaBaseMultitenant.Infrastructure.Persistence;

/// <summary>Contexto scoped del acceso activo y del alcance técnico temporal.</summary>
internal sealed class TenantContext(Func<bool>? hasActiveTransaction = null,
    Func<ExecutionActor?>? executionActor = null,
    Func<bool>? hasOpenConnection = null) : ITenantContext, ITenantScope, ITenantAccessInitializer
{
    private readonly Func<bool> _hasActiveTransaction = hasActiveTransaction ?? (() => false);
    private readonly Func<bool> _hasOpenConnection = hasOpenConnection ?? (() => false);
    private Scope? _activeScope;

    private Guid? _tenantId;
    private TenantKind? _tenantKind;

    internal bool HasBoundTenant => _tenantId is not null || _activeScope is not null;

    /// <summary>Un <see cref="Enter(Guid)"/> técnico sigue abierto: el alcance de solo lectura del asistente nunca lo hereda (ADR 0068 §5).</summary>
    internal bool HasTechnicalScope => _activeScope is not null;

    /// <summary>La organización que fijó el acceso de la petición (<see cref="SetFromAccess"/>), sin el actor ni un alcance técnico.</summary>
    internal (Guid TenantId, TenantKind Kind)? AccessBinding =>
        _activeScope is null && _tenantId is { } tenantId && _tenantKind is { } kind ? (tenantId, kind) : null;

    public Guid? TenantId { get => _tenantId ?? executionActor?.Invoke()?.TenantId; private set => _tenantId = value; }

    public TenantKind? TenantKind { get => HasBoundTenant ? _tenantKind : executionActor?.Invoke()?.TenantKind; private set => _tenantKind = value; }

    public Guid RequiredTenantId => TenantId ??
        throw new InvalidOperationException("The active access has no tenant.");

    internal void SetFromAccess(Guid tenantId, TenantKind kind)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("The tenant id cannot be empty.", nameof(tenantId));
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown tenant kind.");
        }

        if (_activeScope is not null || TenantId is not null || executionActor?.Invoke() is not null
            || _hasActiveTransaction() || _hasOpenConnection())
        {
            throw new InvalidOperationException("The active access cannot change within this scope.");
        }

        TenantId = tenantId;
        TenantKind = kind;
        AmbientTenant.Replace(new(tenantId, kind));
    }

    void ITenantAccessInitializer.SetFromAccess(Guid tenantId, TenantKind kind) => SetFromAccess(tenantId, kind);

    public IDisposable Enter(Guid tenantId) => EnterCore(tenantId, null);

    public IDisposable Enter(Guid tenantId, TenantKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown tenant kind.");
        }

        return EnterCore(tenantId, kind);
    }

    private Scope EnterCore(Guid tenantId, TenantKind? kind)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ArgumentException("The tenant id cannot be empty.", nameof(tenantId));
        }

        if (_hasActiveTransaction())
        {
            throw new InvalidOperationException("Enter must run before opening a transaction.");
        }

        if (_hasOpenConnection())
        {
            throw new InvalidOperationException("Enter must run before opening a database connection.");
        }

        if (executionActor?.Invoke() is not null)
        {
            throw new InvalidOperationException("A technical tenant scope cannot replace an execution actor binding.");
        }

        if (TenantId is { } currentTenantId && currentTenantId != tenantId)
        {
            throw new InvalidOperationException("A different tenant is already active in this scope.");
        }

        if (kind is { } requestedKind && TenantKind is { } currentKind && currentKind != requestedKind)
        {
            throw new InvalidOperationException("A different tenant kind is already active in this scope.");
        }

        var scope = new Scope(this, TenantId, TenantKind, _activeScope, AmbientTenant.Replace(new(tenantId, kind)));
        _activeScope = scope;
        TenantId = tenantId;
        TenantKind = kind;
        return scope;
    }

    private sealed class Scope(
        TenantContext context,
        Guid? previousTenantId,
        TenantKind? previousTenantKind,
        Scope? parent,
        AmbientTenant.Binding? ambient) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            if (!ReferenceEquals(context._activeScope, this))
            {
                throw new InvalidOperationException("Tenant scopes must be disposed in reverse order.");
            }

            context._activeScope = parent;
            context.TenantId = previousTenantId;
            context.TenantKind = previousTenantKind;
            AmbientTenant.Replace(ambient);
            _disposed = true;
        }
    }
}
