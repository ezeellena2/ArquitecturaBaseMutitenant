using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Platform;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Models.OpenRouter;
using ArquitecturaBaseMultitenant.Application.Services.OpenRouter;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.OpenRouter;

/// <summary>El mismo vínculo debe sobrevivir a la lectura de la fila y a la apertura local, sin exponer la clave.</summary>
public sealed class OrganizationOpenRouterConnectionResolverTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Opens_the_version_saved_by_administration_and_only_returns_the_reference()
    {
        using var scene = new Scenario();
        scene.Store.Current = new(scene.Id, 0);
        var test = (await scene.Store.Service.TestAsync(new(0, "sample-private"), Ct)).Value;
        Assert.True((await scene.Store.Service.SaveAsync(new(0, test.TestId, "Cambio de acceso"), Ct)).IsSuccess);
        var row = scene.Store.Current;
        var result = (await scene.OpenAsync(Ct)).Value;
        Assert.Equal(scene.Scope.Connection, result);
        Assert.NotSame(scene.Scope.Connection, result);
        Assert.Equal([scene.Id], scene.Opened);
        Assert.Equal(1, scene.RowReads);
        Assert.Single(scene.Store.Attempts);
        Assert.Equal(row, scene.Store.Current);
        var json = JsonSerializer.Serialize(result);
        Assert.DoesNotContain("sample-private", json);
        Assert.DoesNotContain(row.ProtectedKey!, json);
    }

    [Theory]
    [InlineData("platform")]
    [InlineData("context")]
    [InlineData("personal")]
    [InlineData("other-id")]
    [InlineData("permission")]
    [InlineData("claimed")]
    [InlineData("no-inference")]
    public async Task A_wrong_owner_or_missing_dispatch_authority_cannot_even_read_the_row(string reason)
    {
        using var scene = new Scenario();
        var binding = scene.Attempt.Binding;
        switch (reason)
        {
            case "platform":
                scene.Attempt = scene.Attempt with { Binding = binding with { Account = new(scene.Id, OpenRouterOwner.Platform) } };
                break;
            case "context": scene.Tenant.TenantId = Guid.CreateVersion7(); break;
            case "personal": scene.Tenant.TenantKind = TenantKind.Personal; break;
            case "other-id": scene.Attempt = scene.Attempt with { Binding = binding with { ConnectionId = Guid.CreateVersion7() } }; break;
            case "permission": scene.Scope = scene.Scope with { OperationAllowed = false }; break;
            case "claimed": scene.Held = scene.Held with { ClaimedAttemptId = scene.Attempt.AttemptId }; break;
            case "no-inference": scene.Scope = scene.Scope with { Connection = scene.Scope.Connection! with { CanInfer = false } }; break;
        }
        Assert.Equal(AccessErrors.Wrong, (await scene.OpenAsync(Ct)).Error);
        Assert.Equal(0, scene.RowReads);
        Assert.Empty(scene.Opened);
    }

    [Theory]
    [InlineData("organization")]
    [InlineData("rotation")]
    [InlineData("missing")]
    [InlineData("context")]
    [InlineData("revoked")]
    [InlineData("expired")]
    public async Task Invalid_or_stale_rows_are_rejected_before_opening(string reason)
    {
        using var scene = new Scenario();
        var row = scene.Store.Current;
        switch (reason)
        {
            case "organization": scene.Store.Current = row with { OrganizationId = Guid.CreateVersion7() }; break;
            case "rotation": scene.Store.Current = row with { Version = row.Version + 1 }; break;
            case "missing": scene.Store.Current = row with { ProtectedKey = null }; break;
            case "context": scene.AfterRead = () => scene.Tenant.TenantId = Guid.CreateVersion7(); break;
            case "revoked": scene.AfterRead = () => scene.Scope = scene.Scope with { ChannelAllowed = false }; break;
            case "expired": scene.AfterRead = scene.Expire; break;
        }
        Assert.Equal(AccessErrors.Wrong, (await scene.OpenAsync(Ct)).Error);
        Assert.Equal(1, scene.RowReads);
        Assert.Empty(scene.Opened);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("candidate")]
    [InlineData("invalid")]
    [InlineData("unreadable")]
    public async Task A_test_or_foreign_payload_is_never_a_current_key(string reason)
    {
        using var scene = new Scenario();
        var payload = reason switch
        {
            "foreign" => OrganizationOpenRouterKeyResolver.ProtectCurrent(scene.Store, Guid.CreateVersion7(), "sample-other"),
            "candidate" => scene.Store.Protect("OpenRouter:Test:v2:sample", scene.Id),
            "invalid" => OrganizationOpenRouterKeyResolver.ProtectCurrent(scene.Store, scene.Id, "invalid key"),
            _ => "unavailable",
        };
        scene.Store.Current = scene.Store.Current with { ProtectedKey = payload, LastTestSucceeded = true };
        Assert.Equal(AccessErrors.Wrong, (await scene.OpenAsync(Ct)).Error);
        Assert.Equal([scene.Id], scene.Opened);
        Assert.Empty(scene.Store.Attempts);
    }

    [Theory]
    [InlineData("actor")]
    [InlineData("owner")]
    [InlineData("context")]
    [InlineData("quota")]
    [InlineData("claimed")]
    [InlineData("rotation")]
    [InlineData("expired")]
    public async Task The_reference_is_withheld_if_access_changes_during_open(string change)
    {
        using var scene = new Scenario();
        scene.AfterOpen = () =>
        {
            var current = scene.Scope;
            switch (change)
            {
                case "actor": scene.Scope = current with { Actor = current.Actor with { PeriodId = Guid.CreateVersion7() } }; break;
                case "owner": scene.Scope = current with { OwnerAllowed = false }; break;
                case "context": scene.Tenant.TenantId = Guid.CreateVersion7(); break;
                case "quota": scene.Held = scene.Held with { CoversDailyQuota = false }; break;
                case "claimed": scene.Held = scene.Held with { ClaimedAttemptId = Guid.CreateVersion7() }; break;
                case "rotation": scene.Scope = current with { Connection = current.Connection! with { Version = 2 } }; break;
                case "expired": scene.Expire(); break;
            }
        };
        Assert.Equal(AccessErrors.Wrong, (await scene.OpenAsync(Ct)).Error);
        Assert.Equal([scene.Id], scene.Opened);
        Assert.Equal(1, scene.RowReads);
        Assert.Empty(scene.Store.Attempts);
    }

    [Fact]
    public async Task Cancellation_while_opening_prevents_returning_the_reference()
    {
        using var scene = new Scenario();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        scene.AfterOpen = stop.Cancel;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => scene.OpenAsync(stop.Token));
        Assert.Equal([scene.Id], scene.Opened);
    }

    /// <summary>Comparte el almacén ficticio de administración y permite retirar acceso en los dos cortes de la lectura.</summary>
    internal sealed class Scenario : IOpenRouterReservedUsageSource, IPayloadProtector, IDisposable
    {
        private readonly FakeTimeProvider _clock = new();
        public OrganizationOpenRouterConnectionFixture Store { get; } = new();
        public Guid Id => Store.Actor.OrganizationId;
        public FakeTenantContext Tenant { get; }
        public OpenRouterUsageAttempt Attempt { get; set; }
        public OpenRouterUsageScope Scope { get; set; }
        public OpenRouterUsageReservation Held { get; set; }
        public List<Guid> Opened { get; } = [];
        public int RowReads { get; private set; }
        public Action? AfterRead { get; set; }
        public Action? AfterOpen { get; set; }

        public Scenario()
        {
            Tenant = new() { TenantId = Id, TenantKind = TenantKind.Business };
            Store.Current = new(Id, 1, OrganizationOpenRouterKeyResolver.ProtectCurrent(Store, Id, "sample-private"));
            Store.OnRead = () =>
            {
                RowReads++;
                AfterRead?.Invoke();
            };
            var actor = new OpenRouterUsageActor(Store.Actor.UserId, Access.Business, Id, Store.Actor.PeriodId, "web");
            var request = new OpenRouterUsageRequest("test.helpdesk.classification", "test-model", OpenRouterOwner.Organization);
            Scope = new(actor, request, true, true, true, new(Id, Id, 1, true),
                new(new(Id, OpenRouterOwner.Organization), actor.UserId, 1, true, true));
            Attempt = new(Guid.CreateVersion7(), Guid.CreateVersion7(), OpenRouterUsagePolicy.Resolve(request, Scope).Value);
            Held = new(Attempt.OperationId, Attempt.Binding, null, _clock.GetUtcNow().UtcDateTime.AddMinutes(1), true, true);
        }

        public void Expire() => _clock.Advance(TimeSpan.FromMinutes(1));

        public Task<Result<OpenRouterUsageConnection>> OpenAsync(CancellationToken ct)
        {
            RowReads = 0;
            return new OrganizationOpenRouterConnectionResolver(Tenant, Store, this, this, new(_clock)).OpenAsync(Attempt, ct);
        }

        public Task<(OpenRouterUsageScope? Current, OpenRouterUsageReservation? Reservation)> ReadAsync(
            OpenRouterUsageAttempt attempt, OpenRouterUsagePhase phase, CancellationToken ct)
        {
            Assert.Equal(Attempt, attempt);
            Assert.Equal(OpenRouterUsagePhase.Dispatch, phase);
            return Task.FromResult<(OpenRouterUsageScope?, OpenRouterUsageReservation?)>((Scope, Held));
        }

        public string? TryUnprotect(string protectedPayload, Guid scopeId)
        {
            Opened.Add(scopeId);
            var clear = ((IPayloadProtector)Store).TryUnprotect(protectedPayload, scopeId);
            AfterOpen?.Invoke();
            return clear;
        }

        public string Protect(string payload) => throw new NotSupportedException();
        public string Unprotect(string protectedPayload) => throw new NotSupportedException();
        public void Dispose() => Store.Dispose();
    }
}
