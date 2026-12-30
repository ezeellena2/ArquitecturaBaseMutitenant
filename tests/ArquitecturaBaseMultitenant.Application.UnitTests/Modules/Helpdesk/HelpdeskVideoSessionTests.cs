using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Caching;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Security;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Models.Tenancy;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Integrations;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.Services.Platform;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Auditing;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Simula dos peticiones y la retirada del acceso al terminar la lectura. No guarda datos reales de sesión.</summary>
public sealed class HelpdeskVideoSessionTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture member = new();
    private readonly Guid request = Guid.CreateVersion7();
    private readonly Guid file = Guid.CreateVersion7();
    private readonly FakeTimeProvider clock = new();
    private readonly List<string> order = [];
    private readonly Dictionary<string, (Guid Scope, string Payload)> envelopes = [];
    private HelpdeskVideoSession? current;
    private bool allowed = true;
    private bool audited = true;
    private bool listed = true;
    private bool linked = true;
    private int opens;
    private int refreshes;
    private Action? whileOpening;
    private Action? onRefresh;
    private MemoryStream? stream;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Each_range_requires_the_same_active_session_and_the_original_file(bool platform)
    {
        var service = Service(platform);
        var issued = await service.IssueAsync(request, file, TimeSpan.FromMinutes(5), Ct);
        Assert.True(issued.IsSuccess);
        var token = issued.Value.Proof;
        Assert.Equal(current!.ExpiresAtUtc, issued.Value.ExpiresAtUtc);
        Assert.DoesNotContain(token, issued.Value.ToString(), StringComparison.Ordinal);
        Assert.True((await service.OpenAsync(request, Guid.CreateVersion7(), token, Ct)).IsFailure);
        Assert.True((await service.OpenAsync(Guid.CreateVersion7(), file, token, Ct)).IsFailure);
        Assert.True((await service.OpenAsync(request, file, "wrong", Ct)).IsFailure);
        Assert.Equal(0, opens);
        var result = await service.OpenAsync(request, file, token, Ct);
        Assert.True(result.IsSuccess);
        await result.Value.Content.DisposeAsync();
        Assert.True(refreshes >= 2);
        current = current with { SessionId = Guid.CreateVersion7() };
        Assert.True((await service.OpenAsync(request, file, token, Ct)).IsFailure);
        Assert.Equal(1, opens);
        if (platform) Assert.Equal(["audit", "enter", "exit", "audit", "enter", "exit"], order);
        else Assert.Empty(order);
    }

    [Theory]
    [InlineData("session")]
    [InlineData("expiry")]
    [InlineData("permission")]
    [InlineData("projection")]
    [InlineData("link")]
    public async Task Late_revocation_drops_the_range_and_restores_the_scope(string change)
    {
        var service = Service(true);
        var issued = await service.IssueAsync(request, file, TimeSpan.FromSeconds(20), Ct);
        whileOpening = () =>
        {
            switch (change)
            {
                case "session": current = null; break;
                case "expiry": clock.Advance(TimeSpan.FromSeconds(20)); break;
                case "permission": allowed = false; break;
                case "projection": listed = false; break;
                case "link": linked = false; break;
            }
        };
        var result = await service.OpenAsync(request, file, issued.Value.Proof, Ct);
        Assert.True(result.IsFailure);
        Assert.NotNull(stream);
        Assert.False(stream.CanRead);
        Assert.Equal("exit", order[^1]);
    }

    [Fact]
    public async Task A_missing_ticket_or_failed_audit_prevents_access_to_private_content()
    {
        var service = Service(true);
        listed = false;
        Assert.True((await service.IssueAsync(request, file, TimeSpan.FromSeconds(5), Ct)).IsFailure);
        Assert.Empty(order);
        listed = true;
        audited = false;
        Assert.True((await service.IssueAsync(request, file, TimeSpan.FromSeconds(5), Ct)).IsFailure);
        Assert.Equal(["audit"], order);
        Assert.Empty(envelopes);
    }

    [Fact]
    public async Task A_business_receipt_cannot_cross_organizations_or_survive_revocation_during_open()
    {
        var service = Service(false);
        var original = current!;
        var issued = await service.IssueAsync(request, file, TimeSpan.FromSeconds(30), Ct);
        current = original with { TenantId = Guid.CreateVersion7() };
        Assert.True((await service.OpenAsync(request, file, issued.Value.Proof, Ct)).IsFailure);
        Assert.Equal(0, opens);
        current = original;
        whileOpening = () => current = null;
        Assert.True((await service.OpenAsync(request, file, issued.Value.Proof, Ct)).IsFailure);
        Assert.NotNull(stream);
        Assert.False(stream.CanRead);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("expires")]
    [InlineData("period")]
    public async Task Fresh_authorization_before_delivery_cannot_reuse_cached_permissions(string change)
    {
        var service = Service(false);
        member.Granted = [Permissions.Helpdesk.ReadAll];
        var issued = await service.IssueAsync(request, file, TimeSpan.FromSeconds(10), Ct);
        whileOpening = () => onRefresh = () =>
        {
            switch (change)
            {
                case "permission": member.Granted = []; break;
                case "expires": clock.Advance(TimeSpan.FromSeconds(10)); break;
                case "period": member.PeriodId = Guid.CreateVersion7(); break;
            }
        };
        var result = await service.OpenAsync(request, file, issued.Value.Proof, Ct);
        Assert.True(result.IsFailure);
        Assert.NotNull(stream);
        Assert.False(stream.CanRead);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Revoked_session_during_final_read_disposes_open_content_even_when_interrupted(bool platform, bool cancel)
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var service = Service(platform);
        var issued = await service.IssueAsync(request, file, TimeSpan.FromSeconds(20), Ct);
        Assert.True(issued.IsSuccess);
        whileOpening = () => onRefresh = () =>
        {
            Assert.NotNull(stream);
            Assert.True(stream.CanRead);
            current = null;
            if (!cancel) throw new IOException("Session read interrupted");
            source.Cancel();
            source.Token.ThrowIfCancellationRequested();
        };

        Task OpenAsync() => service.OpenAsync(request, file, issued.Value.Proof, source.Token);
        if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(OpenAsync);
        else await Assert.ThrowsAsync<IOException>(OpenAsync);
        Assert.Null(current);
        Assert.Equal(1, opens);
        Assert.NotNull(stream);
        Assert.False(stream.CanRead);
        if (platform) Assert.Equal(["audit", "enter", "exit", "audit", "enter", "exit"], order);
        else Assert.Empty(order);
    }

    public void Dispose() => stream?.Dispose();

    private HelpdeskVideoPlaybackService Service(bool platform)
    {
        var access = platform ? Access.Platform : Access.Business;
        current = new(Guid.CreateVersion7(), member.UserId, access, platform ? null : member.TenantId,
            clock.GetUtcNow().UtcDateTime.AddMinutes(1));
        var sessions = InterfaceStub.Of<IHelpdeskVideoSessionReader>(new()
        {
            [nameof(IHelpdeskVideoSessionReader.CurrentAsync)] = _ => Task.FromResult(current),
        });
        var cache = InterfaceStub.Of<IRequestCacheGenerations>(new()
        {
            [nameof(IRequestCacheGenerations.RefreshOnNextRead)] = _ => { refreshes++; onRefresh?.Invoke(); return null; },
        });
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => member.UserId,
            ["get_Access"] = _ => access,
            ["get_IntegrationCredentialId"] = _ => null,
            ["get_PlatformSessionId"] = _ => platform ? current?.SessionId : null,
        });
        var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
        {
            [nameof(IPlatformPermissionService.HasPermissionAsync)] = _ => Task.FromResult(allowed),
        });
        var scope = new HelpdeskRequestScope(member.TenantId, member.UserId, member.PeriodId,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
        var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.FindCaptureScopeAsync)] = args =>
            {
                if (platform) Assert.Equal("enter", order[^1]);
                return Task.FromResult<HelpdeskRequestAccessRow?>(linked && Equals(args[0], request) && Equals(args[1], file)
                    ? new(scope) : null);
            },
        });
        var tenant = new FakeTenantContext { TenantId = member.TenantId };
        var videos = new HelpdeskVideoUseContributor(new(member.Guard, reader, user, tenant, permissions, new(true, false)));
        var files = InterfaceStub.Of<IStoredFileReader>(new()
        {
            [nameof(IStoredFileReader.FindActiveAsync)] = _ =>
                Task.FromResult(new StoredFileReadRow("private", null, FileMediaTypes.VideoMp4, "prueba.mp4")),
        });
        var store = InterfaceStub.Of<IFileStore>(new()
        {
            [nameof(IFileStore.OpenReadAsync)] = _ =>
            {
                opens++;
                whileOpening?.Invoke();
                stream = new MemoryStream([1]);
                return Task.FromResult<Stream?>(stream);
            },
        });
        var stored = new StoredFileService(files, store, [videos], clock, NullLogger<StoredFileService>.Instance);
        var guard = new HelpdeskVideoPlaybackGuard(member.Guard, user, videos, files, new StoredFileRangeGuard(stored), clock);
        return new(sessions, cache, guard, new HelpdeskVideoProofGuard(Protector()),
            Platform(user, permissions, reader, cache), new HelpdeskVideoDeliveryGuard(member.Guard, reader), clock, NullLogger<HelpdeskVideoPlaybackService>.Instance);
    }

    private IPayloadProtector Protector() => InterfaceStub.Of<IPayloadProtector>(new()
    {
        [nameof(IPayloadProtector.Protect)] = args =>
        {
            var proof = Guid.CreateVersion7().ToString("N");
            envelopes.Add(proof, ((Guid)args[1]!, (string)args[0]!));
            return proof;
        },
        [nameof(IPayloadProtector.TryUnprotect)] = args =>
            envelopes.TryGetValue((string)args[0]!, out var item) && Equals(args[1], item.Scope) ? item.Payload : null,
    });

    private HelpdeskVideoPlatformGuard Platform(ICurrentUser user, IPlatformPermissionService permissions,
        IHelpdeskRequestReader reader, IRequestCacheGenerations cache)
    {
        var tenants = InterfaceStub.Of<ITenantReader>(new()
        {
            [nameof(ITenantReader.FindByIdAsync)] = _ =>
                Task.FromResult<TenantRow?>(new(member.TenantId, TenantKind.Business, TenantStatus.Active, "Delta")),
        });
        var tickets = InterfaceStub.Of<IPlatformHelpdeskReader>(new()
        {
            [nameof(IPlatformHelpdeskReader.FindAsync)] = _ => Task.FromResult<PlatformHelpdeskRequestResponse?>(listed
                ? new(request, member.TenantId, "Delta", "Privado", HelpdeskRequestType.Problem, HelpdeskRequestStatus.Received,
                    "SOP-1", clock.GetUtcNow().UtcDateTime, true, HelpdeskDeliveryState.Delivered, null) : null),
        });
        var authorization = InterfaceStub.Of<IPlatformScopeAccessService>(new()
        {
            [nameof(IPlatformScopeAccessService.AuthorizeAsync)] = args =>
            {
                order.Add("audit");
                Assert.Equal(member.TenantId, args[0]);
                Assert.Equal(PlatformPermissions.Helpdesk.Read, args[3]);
                var evidence = Assert.IsType<SecurityEventChanges>(args[4]).ToJson();
                Assert.Contains(file.ToString(), evidence, StringComparison.Ordinal);
                Assert.Contains(request.ToString(), evidence, StringComparison.Ordinal);
                Assert.DoesNotContain("Privado", evidence, StringComparison.Ordinal);
                return Task.FromResult(audited ? Result.Success(member.UserId) : Result.Failure<Guid>(HelpdeskRequestErrors.NotFound));
            },
        });
        var scope = InterfaceStub.Of<ITenantScope>(new()
        {
            [nameof(ITenantScope.Enter)] = _ =>
            {
                Assert.Equal("audit", order[^1]);
                order.Add("enter");
                return new Exit(order);
            },
        });
        return new(new PlatformHelpdeskAccessGuard(user, permissions, new(true, false)),
            new PlatformActionGuard(authorization, scope, tenants), tickets, reader, cache);
    }

    private sealed class Exit(List<string> events) : IDisposable
    {
        public void Dispose() => events.Add("exit");
    }
}
