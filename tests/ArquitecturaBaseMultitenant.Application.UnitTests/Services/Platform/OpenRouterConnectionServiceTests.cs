using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Platform;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Application.Validation.Platform;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authentication;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Settings;
using ArquitecturaBaseMultitenant.Domain.Users;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Platform;

public sealed class OpenRouterConnectionServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const string Candidate = "candidate-fixture";
    private const string Reason = "Renovación de acceso";

    [Fact]
    public async Task Only_a_tested_candidate_can_replace_the_shared_connection_once()
    {
        using var f = new Fixture();
        Assert.False((await f.Service.GetAsync(Ct)).Value.Configured);
        var id = await f.ProbeAsync();
        Assert.Null(f.Current);
        var first = (await f.Service.SaveAsync(new(0, id, Reason), Ct)).Value;
        Assert.True(first.Configured);
        Assert.Equal(1u, first.Version);
        Assert.Equal(f.UserId, f.Current!.ChangedBy);
        Assert.NotEqual(Candidate, f.Current.ProtectedKey);
        Assert.DoesNotContain(Candidate, JsonSerializer.Serialize(first));
        Assert.DoesNotContain(Candidate, new TestOpenRouterConnectionRequest(0, Candidate).ToString());
        Assert.DoesNotContain(id.ToString(), new SaveOpenRouterConnectionRequest(0, id, Reason).ToString());
        Assert.DoesNotContain(id.ToString(), Assert.Single(f.Events).Changes);
        Assert.Equal(Reason, f.Events[0].Reason);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.SaveAsync(new(0, id, Reason), Ct)).Error);
        Assert.Equal(1, f.Work.Commits);

        var original = f.Current;
        f.Accept = false;
        var rejected = (await f.Service.TestAsync(new(1, "rejected"), Ct)).Value;
        Assert.False(rejected.Success);
        Assert.Null(rejected.TestId);
        Assert.Same(original, f.Current);
        f.Accept = true;
        var replacement = await f.ProbeAsync("replacement");
        Assert.Same(original, f.Current);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        var changed = (await f.Service.SaveAsync(new(1, replacement, Reason), Ct)).Value;
        Assert.Equal(2u, changed.Version);
        Assert.NotEqual(original.ProtectedKey, f.Current!.ProtectedKey);
        Assert.Equal(2, f.Events.Count);
        Assert.Equal(2, f.Work.Commits);
    }

    [Theory]
    [InlineData(Access.Business, true, false)]
    [InlineData(Access.Consumer, true, false)]
    [InlineData(Access.Platform, false, false)]
    [InlineData(Access.Platform, true, true)]
    public async Task Another_access_or_integration_cannot_manage_the_connection(Access access, bool permission, bool integration)
    {
        using var f = new Fixture { Scope = access, Permission = permission, Integration = integration };
        Assert.Equal("Http.Forbidden", (await f.Service.GetAsync(Ct)).Error.Code);
        Assert.Equal("Http.Forbidden", (await f.Service.TestAsync(new(0, Candidate), Ct)).Error.Code);
        Assert.Equal("Http.Forbidden", (await f.Service.SaveAsync(new(0, Guid.NewGuid(), Reason), Ct)).Error.Code);
        Assert.Empty(f.Calls);
        Assert.Equal(0, f.Work.Transactions);
    }

    [Fact]
    public async Task Recent_authentication_and_permission_survive_neither_revocation_nor_a_session_switch()
    {
        using var f = new Fixture { Recent = false };
        Assert.True((await f.Service.GetAsync(Ct)).IsSuccess);
        Assert.Equal(PlatformReauthenticationErrors.Required, (await f.Service.TestAsync(new(0, Candidate), Ct)).Error);
        Assert.Empty(f.Calls);
        f.Recent = true;
        f.DuringCheck = () => f.Permission = false;
        Assert.Equal("Http.Forbidden", (await f.Service.TestAsync(new(0, Candidate), Ct)).Error.Code);
        Assert.Empty(f.Proofs);
        f.Permission = true;
        f.DuringCheck = () => f.Session = Guid.NewGuid();
        Assert.True((await f.Service.TestAsync(new(0, Candidate), Ct)).IsFailure);
        Assert.Empty(f.Proofs);
    }

    [Theory]
    [InlineData("operator")]
    [InlineData("session")]
    [InlineData("proof")]
    [InlineData("missing")]
    [InlineData("expired")]
    [InlineData("lock")]
    [InlineData("permission")]
    [InlineData("version")]
    public async Task A_stale_or_foreign_proof_never_reaches_storage(string fault)
    {
        using var f = new Fixture();
        var id = await f.ProbeAsync();
        switch (fault)
        {
            case "operator": f.UserId = Guid.NewGuid(); break;
            case "session": f.Session = Guid.NewGuid(); break;
            case "proof": f.Proofs[id] = f.Proofs[id] with { Id = Guid.NewGuid() }; break;
            case "missing": f.Proofs.Clear(); break;
            case "expired": f.Clock.Advance(PlatformSession.RecentProofWindow); break;
            case "lock": f.OnLock = () => f.Clock.Advance(PlatformSession.RecentProofWindow); break;
            case "permission": f.OnLock = () => f.Permission = false; break;
            case "version": f.OnLock = () => f.Version++; break;
        }
        Assert.True((await f.Service.SaveAsync(new(0, id, Reason), Ct)).IsFailure);
        Assert.Null(f.Current);
        Assert.Empty(f.Events);
        Assert.Equal(0, f.Work.Commits);
    }

    [Fact]
    public async Task Rechecking_the_saved_key_records_health_without_creating_a_replacement()
    {
        using var f = new Fixture();
        var id = await f.ProbeAsync();
        Assert.True((await f.Service.SaveAsync(new(0, id, Reason), Ct)).IsSuccess);
        var original = f.Current!;
        f.Clock.Advance(TimeSpan.FromMinutes(1));
        f.Accept = false;
        var result = (await f.Service.TestAsync(new(1, null), Ct)).Value;
        Assert.False(result.Success);
        Assert.Null(result.TestId);
        Assert.Equal(new[] { Candidate, Candidate }, f.Calls);
        Assert.Equal(original.ProtectedKey, f.Current!.ProtectedKey);
        Assert.Equal(original.ChangedAtUtc, f.Current.ChangedAtUtc);
        Assert.False((await f.Service.GetAsync(Ct)).Value.LastTestSucceeded);
        Assert.Equal(2, f.Events.Count);
    }

    [Fact]
    public async Task Invalid_inputs_and_stale_versions_do_not_contact_the_provider()
    {
        using var f = new Fixture();
        foreach (var key in new string?[] { null, "", " ", "two words", "line\r\nbreak", new string('a', 4097) })
            Assert.True((await f.Service.TestAsync(new(0, key), Ct)).IsFailure);
        Assert.True((await f.Service.TestAsync(new(null, Candidate), Ct)).IsFailure);
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.TestAsync(new(1, Candidate), Ct)).Error);
        Assert.Empty(f.Calls);
        var id = await f.ProbeAsync();
        Assert.True((await f.Service.SaveAsync(new(0, id, " "), Ct)).IsFailure);
        Assert.Equal(0, f.Work.Commits);
    }

    [Fact]
    public async Task A_reason_cannot_copy_a_credential_or_receipt_into_the_audit()
    {
        using var f = new Fixture();
        var original = await f.ProbeAsync();
        Assert.True((await f.Service.SaveAsync(new(0, original, Reason), Ct)).IsSuccess);
        var next = await f.ProbeAsync("new-fixture");
        foreach (var privateValue in new[] { Candidate, "new-fixture", next.ToString(), next.ToString("N").ToUpperInvariant() })
            Assert.True((await f.Service.SaveAsync(new(1, next, $"Motivo {privateValue}"), Ct)).IsFailure);
        Assert.Single(f.Events);
        Assert.Equal(1, f.Work.Commits);
        Assert.True((await f.Service.SaveAsync(new(1, next, Reason), Ct)).IsSuccess);
    }

    [Fact]
    public async Task A_concurrent_change_or_unavailable_proof_store_never_issues_a_receipt()
    {
        using var f = new Fixture();
        f.DuringCheck = () => f.Version++;
        Assert.Equal(RequestErrors.ConcurrencyConflict, (await f.Service.TestAsync(new(0, Candidate), Ct)).Error);
        f.DuringCheck = null;
        f.CanStore = false;
        Assert.True((await f.Service.TestAsync(new(1, Candidate), Ct)).IsFailure);
        Assert.Empty(f.Proofs);
        Assert.Empty(f.Events);
        Assert.Null(f.Current);
    }

    [Theory]
    [InlineData(2000, false, false)]
    [InlineData(1000, false, false)]
    [InlineData(1000, true, false)]
    [InlineData(999, true, true)]
    public async Task Replacement_depends_on_provider_expiry_at_the_lock(int delayMs, bool waitAtLock, bool valid)
    {
        using var f = new Fixture();
        Assert.True((await f.Service.SaveAsync(new(0, await f.ProbeAsync(), Reason), Ct)).IsSuccess);
        var original = f.Current;
        f.ExpiresAt = f.Clock.GetUtcNow().AddSeconds(1);
        var id = await f.ProbeAsync("replacement");
        Assert.Equal(f.ExpiresAt.Value.UtcDateTime, f.Proofs[id].Validity.ExpiresAtUtc);
        var delay = TimeSpan.FromMilliseconds(delayMs);
        if (waitAtLock) f.OnLock = () => f.Clock.Advance(delay);
        else f.Clock.Advance(delay);

        var result = await f.Service.SaveAsync(new(1, id, Reason), Ct);
        Assert.Equal(valid, result.IsSuccess);
        Assert.Equal(valid ? 2u : 1u, f.Version);
        Assert.Equal(valid ? 2 : 1, f.Work.Commits);
        Assert.Equal(f.Work.Commits, f.Events.Count);
        if (valid) Assert.NotSame(original, f.Current);
        else Assert.Same(original, f.Current);
        Assert.Equal(2, f.Calls.Count);
    }

    [Fact]
    public async Task Expiry_while_testing_a_candidate_does_not_issue_a_receipt()
    {
        using var f = new Fixture();
        f.ExpiresAt = f.Clock.GetUtcNow().AddSeconds(1);
        f.DuringCheck = () => f.Clock.Advance(TimeSpan.FromSeconds(1));
        var result = (await f.Service.TestAsync(new(0, Candidate), Ct)).Value;
        Assert.False(result.Success);
        Assert.Null(result.TestId);
        Assert.Empty(f.Proofs);
        Assert.Empty(f.Events);
    }

    [Fact]
    public async Task Recovery_after_key_loss_keeps_the_free_text_out_of_the_audit()
    {
        using var f = new Fixture();
        Assert.True((await f.Service.SaveAsync(new(0, await f.ProbeAsync(), Reason), Ct)).IsSuccess);
        var original = f.Current!;
        f.Unreadable = original.ProtectedKey;
        var next = await f.ProbeAsync("replacement");
        var saved = await f.Service.SaveAsync(new(1, next, $"Recuperación privada {Candidate}"), Ct);
        Assert.True(saved.IsSuccess);
        Assert.Equal(2u, saved.Value.Version);
        Assert.NotEqual(original.ProtectedKey, f.Current!.ProtectedKey);
        Assert.Equal(2, f.Events.Count);
        var recovery = f.Events[1];
        Assert.Equal("OpenRouter.Recovery", recovery.Reason);
        Assert.False(string.IsNullOrWhiteSpace(recovery.Reason));
        Assert.DoesNotContain(Candidate, recovery.Reason);
        Assert.DoesNotContain("Recuperación privada", recovery.Reason);
        Assert.DoesNotContain(Candidate, recovery.Changes);
        Assert.DoesNotContain(next.ToString(), recovery.Reason);
    }

    private sealed class Fixture : IDisposable, ICurrentUser, IOpenRouterConnectionRepository, IOpenRouterAccountClient,
        IOpenRouterConnectionProofStore, IPayloadProtector, ISecurityEventRepository, IRequestInfo
    {
        private readonly ServiceFixture<OpenRouterConnectionService> fixture = new(
            new TestOpenRouterConnectionRequestValidator(), new SaveOpenRouterConnectionRequestValidator());
        private readonly Dictionary<string, string> keys = [];
        public Guid UserId { get; set; } = Guid.NewGuid();
        public Guid Session { get; set; } = Guid.NewGuid();
        public Access Scope { get; init; } = Access.Platform;
        public bool Integration { get; init; }
        public bool Permission { get; set; } = true;
        public bool Recent { get; set; } = true;
        public bool Accept { get; set; } = true;
        public bool CanStore { get; set; } = true;
        public DateTimeOffset? ExpiresAt { get; set; }
        public string? Unreadable { get; set; }
        public Action? DuringCheck { get; set; }
        public Action? OnLock { get; set; }
        public uint Version { get; set; }
        public PlatformOpenRouterConnection? Current { get; private set; }
        public List<string> Calls { get; } = [];
        public List<SecurityEvent> Events { get; } = [];
        public Dictionary<Guid, PendingOpenRouterConnection> Proofs { get; } = [];
        public Microsoft.Extensions.Time.Testing.FakeTimeProvider Clock => fixture.TimeProvider;
        public FakeUnitOfWork Work { get; } = new();
        public OpenRouterConnectionService Service { get; }
        Guid? ICurrentUser.UserId => UserId;
        Guid? ICurrentUser.PlatformSessionId => Session;
        Guid? ICurrentUser.IntegrationCredentialId => Integration ? UserId : null;
        Access? ICurrentUser.Access => Scope;
        public string? IpAddress => null;
        public string? UserAgent => null;

        public Fixture()
        {
            var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
            {
                ["HasPermissionAsync"] = args => Task.FromResult(Permission && Equals(args[0], UserId)
                    && Equals(args[1], PlatformPermissions.Settings.Manage)),
            });
            var sessions = InterfaceStub.Of<IPlatformSessionService>(new()
            {
                ["CheckSessionAsync"] = _ => Task.FromResult(Result.Success()),
                ["RequireRecentProofAsync"] = _ => Task.FromResult(Recent ? Result.Success() : Result.Failure(PlatformReauthenticationErrors.Required)),
            });
            Service = new(this, this, this, this, new(this, permissions, sessions), new(this, this, Clock, this),
                fixture.Validator, Work, Clock, fixture.Logger);
        }

        public async Task<Guid> ProbeAsync(string key = Candidate)
        {
            var result = await Service.TestAsync(new(Version, key), Ct);
            Assert.True(result.IsSuccess);
            Assert.True(result.Value.Success);
            return Assert.IsType<Guid>(result.Value.TestId);
        }

        public Task<(uint, PlatformOpenRouterConnection?)> ReadAsync(CancellationToken ct) => Task.FromResult((Version, Current));

        public Task<(uint, PlatformOpenRouterConnection?)> LockAsync(CancellationToken ct)
        {
            Assert.True(Work.InTransaction);
            OnLock?.Invoke();
            return ReadAsync(ct);
        }

        public void Set(PlatformOpenRouterConnection connection)
        {
            Assert.True(Work.InTransaction);
            Current = connection;
            Version++;
        }

        public Task<OpenRouterKeyValidity?> CheckAsync(string apiKey, CancellationToken ct)
        {
            Assert.False(Work.InTransaction);
            Calls.Add(apiKey);
            var accepted = Accept && (ExpiresAt is null || ExpiresAt > Clock.GetUtcNow());
            DuringCheck?.Invoke();
            return Task.FromResult<OpenRouterKeyValidity?>(accepted ? new(ExpiresAt?.UtcDateTime) : null);
        }

        public Task<bool> StoreAsync(PendingOpenRouterConnection proof, CancellationToken ct) =>
            Task.FromResult(CanStore && Proofs.TryAdd(proof.Id, proof));
        public Task<PendingOpenRouterConnection?> ReadAsync(Guid testId, Guid operatorId, Guid sessionId, CancellationToken ct) =>
            Task.FromResult(Proofs.GetValueOrDefault(testId));

        public string Protect(string payload, Guid scopeId)
        {
            Assert.Equal(PlatformOpenRouterConnection.ProtectionScope, scopeId);
            var token = Guid.NewGuid().ToString("N");
            keys.Add(token, payload);
            return token;
        }
        public string Unprotect(string payload, Guid scopeId) => payload == Unreadable
            ? throw new System.Security.Cryptography.CryptographicException()
            : keys[payload];
        public string Protect(string payload) => throw new NotSupportedException();
        public string Unprotect(string payload) => throw new NotSupportedException();
        public void Add(SecurityEvent securityEvent)
        {
            Assert.True(Work.InTransaction);
            Events.Add(securityEvent);
        }
        public void Dispose() => fixture.Dispose();
    }
}
