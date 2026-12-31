using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Application.Validation.Platform;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>Dos organizaciones pueden compartir usuario, pero nunca estado ni comprobantes.</summary>
internal sealed class OrganizationOpenRouterConnectionFixture : IOrganizationOpenRouterSession, IOpenRouterAccountClient,
    IOrganizationOpenRouterConnectionRepository, IOrganizationOpenRouterConnectionProofStore, IPayloadProtector, IDisposable
{
    private readonly ServiceFixture<OrganizationOpenRouterConnectionService> fixture = new(
        new TestOpenRouterConnectionRequestValidator(), new SaveOpenRouterConnectionRequestValidator());
    private readonly Dictionary<Guid, OrganizationOpenRouterConnection> rows = [];
    private readonly Dictionary<(Guid, string), string> payloads = [];
    private readonly FakeUnitOfWork work = new();
    public OrganizationOpenRouterActor Actor { get; set; } = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
    public bool CanManage { get; set; } = true;
    public bool Recent { get; set; } = true;
    public bool Accepted { get; set; } = true;
    public bool Available { get; set; } = true;
    public DateTime? Expiration { get; set; }
    public List<string> Attempts { get; } = [];
    public List<string?> Reasons { get; } = [];
    public OrganizationOpenRouterConnectionProof? Proof { get; set; }
    public Action? OnAttempt { get; set; }
    public Action? OnLock { get; set; }
    public Action? OnRead { get; set; }
    public Action? OnStore { get; set; }
    public Action? OnCommit { get; set; }
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromMinutes(3);
    public DateTime? ProofReadAtUtc { get; private set; }
    public DateTime Now => fixture.TimeProvider.GetUtcNow().UtcDateTime;
    public void Advance(TimeSpan duration) => fixture.TimeProvider.Advance(duration);
    public OrganizationOpenRouterConnection Current
    {
        get => rows.GetValueOrDefault(Actor.OrganizationId) ?? new(Actor.OrganizationId, 0);
        set => rows[Actor.OrganizationId] = value;
    }

    public OrganizationOpenRouterConnectionService Service => new(this, this, this, this, Guard(),
        fixture.Validator, work, fixture.TimeProvider, fixture.Logger);

    private OrganizationOpenRouterConnectionGuard Guard()
    {
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => Actor.UserId,
            ["get_Access"] = _ => Access.Business,
            ["get_IntegrationCredentialId"] = _ => null,
            ["get_PlatformSessionId"] = _ => null,
        });
        var tenant = new FakeTenantContext { TenantId = Actor.OrganizationId, TenantKind = TenantKind.Business };
        var status = InterfaceStub.Of<IAccessStatusCache>(new()
        {
            [nameof(IAccessStatusCache.GetUserStatusAsync)] = _ => Task.FromResult<UserStatus?>(UserStatus.Active),
            [nameof(IAccessStatusCache.GetMemberStatusAsync)] = _ => Task.FromResult<MemberStatus?>(MemberStatus.Active),
        });
        var tenants = InterfaceStub.Of<ITenantStatusCache>(new()
        {
            [nameof(ITenantStatusCache.GetStatusAsync)] = _ => Task.FromResult<TenantStatus?>(TenantStatus.Active),
        });
        var members = InterfaceStub.Of<IMemberReader>(new()
        {
            [nameof(IMemberReader.FindByUserIdAsync)] = _ => Task.FromResult<MemberRow?>(new(Actor.OrganizationId,
                Actor.UserId, MemberStatus.Active, UserStatus.Active, null, Actor.PeriodId)),
        });
        var permissions = InterfaceStub.Of<IPermissionService>(new()
        {
            [nameof(IPermissionService.GetOrganizationPermissionsAsync)] = _ =>
                Task.FromResult<IReadOnlyList<string>>(CanManage ? [Permissions.Settings.Manage] : []),
        });
        var generations = InterfaceStub.Of<IRequestCacheGenerations>(new()
        {
            [nameof(IRequestCacheGenerations.RefreshOnNextRead)] = _ => null,
        });
        return new(user, tenant, this, status, tenants, members, permissions, generations);
    }

    public Task<Result<OrganizationOpenRouterActor>> ReadAsync(bool requireRecent, CancellationToken ct) =>
        Task.FromResult<Result<OrganizationOpenRouterActor>>(requireRecent && !Recent ? AccessErrors.Wrong : Actor);

    public Task<OrganizationOpenRouterConnection> ReadAsync(CancellationToken ct)
    {
        var row = Current;
        OnRead?.Invoke();
        return Task.FromResult(row);
    }

    public Task<OrganizationOpenRouterConnection> LockAsync(CancellationToken ct)
    {
        Assert.True(work.InTransaction);
        OnLock?.Invoke();
        return Task.FromResult(Current);
    }

    public void Set(OrganizationOpenRouterConnection connection, Guid userId, string? safeReason)
    {
        Assert.True(work.InTransaction);
        Assert.Equal(Actor.OrganizationId, connection.OrganizationId);
        Assert.Equal(Actor.UserId, userId);
        Assert.Equal(Current.Version, connection.Version);
        Current = connection with { Version = connection.Version + 1 };
        Reasons.Add(safeReason);
        OnCommit?.Invoke();
    }

    public Task<OpenRouterKeyValidity?> CheckAsync(string apiKey, CancellationToken ct)
    {
        Assert.False(work.InTransaction);
        Attempts.Add(apiKey);
        OnAttempt?.Invoke();
        return Task.FromResult<OpenRouterKeyValidity?>(Accepted ? new(Expiration) : null);
    }

    public Task<bool> StoreAsync(OrganizationOpenRouterConnectionProof proof, CancellationToken ct)
    {
        Assert.False(work.InTransaction);
        OnStore?.Invoke();
        if (Available) Proof = proof;
        return Task.FromResult(Available);
    }

    // Devuelve incluso pruebas ajenas o vencidas para exigir el control independiente del servicio.
    public Task<OrganizationOpenRouterConnectionProof?> ReadAsync(Guid id, OrganizationOpenRouterActor actor, CancellationToken ct)
    {
        ProofReadAtUtc = Now;
        return Task.FromResult(Proof);
    }

    public string Protect(string payload, Guid scopeId)
    {
        var token = Guid.NewGuid().ToString("N");
        payloads.Add((scopeId, token), payload);
        return token;
    }

    public string Unprotect(string protectedPayload, Guid scopeId) =>
        payloads.TryGetValue((scopeId, protectedPayload), out var value) ? value : throw new System.Security.Cryptography.CryptographicException();

    public string Protect(string payload) => throw new NotSupportedException();
    public string Unprotect(string protectedPayload) => throw new NotSupportedException();
    public void Dispose() => fixture.Dispose();
}
