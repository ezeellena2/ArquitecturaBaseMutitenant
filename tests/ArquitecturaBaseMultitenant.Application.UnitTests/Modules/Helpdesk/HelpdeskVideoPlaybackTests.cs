using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Models;
using ArquitecturaBaseMultitenant.Application.Modules.Helpdesk.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Application.UnitTests.TestDoubles;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Helpdesk;
using ArquitecturaBaseMultitenant.Domain.Results;
using ArquitecturaBaseMultitenant.Domain.Users;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.Helpdesk;

/// <summary>Una autorización breve nunca reemplaza la lectura de acceso y vínculo de cada parte.</summary>
public sealed class HelpdeskVideoPlaybackTests : IDisposable
{
    public void Dispose() => lastStream?.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly HelpdeskAccessFixture actor = new();
    private readonly StoredFileReadTarget target = new(Guid.CreateVersion7(), Guid.CreateVersion7());
    private readonly Guid session = Guid.CreateVersion7();
    private readonly FakeTimeProvider clock = new();
    private readonly TimeSpan lifetime = TimeSpan.FromSeconds(15);
    private bool linked = true;
    private bool platformRead = true;
    private int opens;
    private MemoryStream? lastStream;
    private Action? onOpen;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Revocation_between_ranges_never_opens_the_store_again(bool platform)
    {
        var guard = Playback(platform);
        var file = platform ? target with { ParentId = actor.TenantId } : target;
        var grant = await guard.IssueAsync(file, session, lifetime, Ct);
        Assert.NotNull(grant);
        var first = await guard.OpenAsync(file, session, grant, Ct);
        Assert.True(first.IsSuccess);
        await using var stream = first.Value.Content;
        Assert.Equal(StoredFileDelivery.InlineWithRanges, first.Value.Delivery);
        Assert.Equal(0, stream.Position);
        stream.Seek(2, SeekOrigin.Begin);
        Assert.Equal(3, stream.ReadByte());
        actor.Granted = [];
        platformRead = false;
        var second = await guard.OpenAsync(file, session, grant, Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, second.Error);
        Assert.Equal(1, opens);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("link")]
    [InlineData("period")]
    [InlineData("expiry")]
    public async Task Revocation_during_open_disposes_the_stream_without_delivery(string change)
    {
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        var guard = Playback();
        var grant = await guard.IssueAsync(target, session, lifetime, Ct);
        Assert.NotNull(grant);
        onOpen = () =>
        {
            switch (change)
            {
                case "permission": actor.Granted = []; break;
                case "link": linked = false; break;
                case "period": actor.PeriodId = Guid.CreateVersion7(); break;
                case "expiry": clock.Advance(lifetime); break;
            }
        };
        var result = await guard.OpenAsync(target, session, grant, Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, result.Error);
        Assert.NotNull(lastStream);
        Assert.False(lastStream.CanRead);
    }

    [Fact]
    public async Task A_receipt_is_bound_to_the_session_period_request_and_file_even_for_read_all()
    {
        actor.Granted = [Permissions.Helpdesk.ReadAll];
        var guard = Playback();
        Assert.Null(await guard.IssueAsync(target, Guid.Empty, lifetime, Ct));
        Assert.Null(await guard.IssueAsync(target, session, TimeSpan.Zero, Ct));
        var grant = await guard.IssueAsync(target, session, lifetime, Ct);
        Assert.NotNull(grant);
        Assert.True((await guard.OpenAsync(target, Guid.CreateVersion7(), grant, Ct)).IsFailure);
        Assert.True((await guard.OpenAsync(target with { FileId = Guid.CreateVersion7() }, session, grant, Ct)).IsFailure);
        Assert.True((await guard.OpenAsync(target with { ResourceId = Guid.CreateVersion7() }, session, grant, Ct)).IsFailure);
        actor.PeriodId = Guid.CreateVersion7();
        Assert.True((await guard.OpenAsync(target, session, grant, Ct)).IsFailure);
        Assert.Equal(0, opens);
    }

    [Fact]
    public async Task Disabled_feature_detached_file_or_integration_cannot_start_playback()
    {
        var guard = Playback();
        linked = false;
        Assert.Null(await guard.IssueAsync(target, session, lifetime, Ct));
        linked = true;
        actor.Enabled = false;
        Assert.Null(await guard.IssueAsync(target, session, lifetime, Ct));
        actor.Enabled = true;
        actor.CredentialId = Guid.CreateVersion7();
        Assert.Null(await guard.IssueAsync(target, session, lifetime, Ct));
        Assert.Equal(0, opens);
    }

    [Fact]
    public async Task A_non_seekable_source_is_disposed_instead_of_sending_the_entire_video()
    {
        await using var content = new UnseekableStream();
        var service = InterfaceStub.Of<IStoredFileService>(new()
        {
            [nameof(IStoredFileService.OpenAsync)] = _ =>
            {
                Result<StoredFileResponse> result = new StoredFileResponse(content, FileMediaTypes.VideoMp4,
                    "prueba.mp4", StoredFileDelivery.InlineWithRanges);
                return Task.FromResult(result);
            },
        });
        var guard = new StoredFileRangeGuard(service);
        var result = await guard.OpenAsync(new(HelpdeskVideoUseContributor.Use, target, _ => Task.FromResult(true),
            HelpdeskRequestErrors.NotFound), Ct);
        Assert.Equal(HelpdeskRequestErrors.NotFound, result.Error);
        Assert.False(content.CanRead);
    }

    private sealed class UnseekableStream : MemoryStream
    {
        public override bool CanSeek => false;
    }

    private HelpdeskVideoPlaybackGuard Playback(bool platform = false)
    {
        var scope = new HelpdeskRequestScope(actor.TenantId, actor.UserId, actor.PeriodId,
            HelpdeskVisibility.Private, HelpdeskRequestStatus.Received);
        var reader = InterfaceStub.Of<IHelpdeskRequestReader>(new()
        {
            [nameof(IHelpdeskRequestReader.FindCaptureScopeAsync)] = _ =>
                Task.FromResult<HelpdeskRequestAccessRow?>(linked ? new(scope) : null),
        });
        var user = InterfaceStub.Of<ICurrentUser>(new()
        {
            ["get_UserId"] = _ => actor.UserId,
            ["get_Access"] = _ => platform ? Access.Platform : Access.Business,
            ["get_IntegrationCredentialId"] = _ => actor.CredentialId,
        });
        var permissions = InterfaceStub.Of<IPlatformPermissionService>(new()
        {
            [nameof(IPlatformPermissionService.HasPermissionAsync)] = _ => Task.FromResult(platformRead),
        });
        var tenant = new FakeTenantContext { TenantId = actor.TenantId };
        var images = new HelpdeskFileUseContributor(actor.Guard, reader, user, tenant, permissions, new(true, false));
        var files = InterfaceStub.Of<IStoredFileReader>(new()
        {
            [nameof(IStoredFileReader.FindActiveAsync)] = args =>
            {
                Assert.Equal(HelpdeskVideoUseContributor.Use, args[0]);
                return Task.FromResult(new StoredFileReadRow("local", null, FileMediaTypes.VideoMp4, "test.mp4"));
            },
        });
        var store = InterfaceStub.Of<IFileStore>(new()
        {
            [nameof(IFileStore.OpenReadAsync)] = _ =>
            {
                opens++;
                onOpen?.Invoke();
                lastStream = new MemoryStream([1, 2, 3]);
                return Task.FromResult<Stream?>(lastStream);
            },
        });
        var videos = new HelpdeskVideoUseContributor(images);
        var service = new StoredFileService(files, store, [videos], clock, NullLogger<StoredFileService>.Instance);
        return new(actor.Guard, user, videos, files, new StoredFileRangeGuard(service), clock);
    }
}
