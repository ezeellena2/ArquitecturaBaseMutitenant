using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Interfaces.Services;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Models;
using ArquitecturaBaseMultitenant.Application.Modules.WhatsApp.Services;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Authorization;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Domain.Users;
using ArquitecturaBaseMultitenant.Domain.WhatsApp;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Modules.WhatsApp;

public sealed class WhatsAppChatFilePolicyTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Platform_read_rechecks_permission_and_link_after_open_and_closes_the_stream_if_revoked(bool revokeLink)
    {
        var target = new StoredFileReadTarget(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var user = new PlatformUser(Guid.NewGuid());
        var permission = new PlatformPermission(user.UserId!.Value);
        var links = new Links(target);
        var policy = new WhatsAppChatFileUseContributor(user, new NoTenant(), null!, null!, permission, links);
        var storage = new Storage(() =>
        {
            if (revokeLink) links.Active = false;
            else permission.Active = false;
        });
        var stored = new StoredFileService(new FileReader(), storage, [policy], new FakeTimeProvider(),
            NullLogger<StoredFileService>.Instance);

        var result = await stored.OpenAsync(WhatsAppChatMediaPolicy.Use, target, StoredFileVariant.Content, Ct);

        Assert.Equal(WhatsAppErrors.ChatFileNotFoundCode, result.Error.Code);
        Assert.Equal(2, permission.Checks);
        Assert.Equal(revokeLink ? 2 : 1, links.Checks);
        Assert.False(storage.Content.CanRead);
    }

    private sealed class PlatformUser(Guid id) : ICurrentUser
    {
        public Guid? UserId => id;
        public Access? Access => Domain.Users.Access.Platform;
    }

    private sealed class NoTenant : ITenantContext
    {
        public Guid? TenantId => null;
        public TenantKind? TenantKind => null;
        public Guid RequiredTenantId => throw new NotSupportedException();
    }

    private sealed class PlatformPermission(Guid viewer) : IPlatformPermissionService
    {
        public bool Active { get; set; } = true;
        public int Checks { get; private set; }

        public Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct)
        {
            Checks++;
            Assert.Equal(viewer, userId);
            Assert.Equal(PlatformPermissions.WhatsApp.Attend, permission);
            return Task.FromResult(Active);
        }

        public Task<IReadOnlyList<string>> GetPermissionsAsync(Guid userId, CancellationToken ct) => throw new NotSupportedException();
    }

    private sealed class Links(StoredFileReadTarget expected) : IWhatsAppChatFileReader
    {
        public bool Active { get; set; } = true;
        public int Checks { get; private set; }

        public Task<bool> ExistsPlatformLinkAsync(StoredFileReadTarget target, CancellationToken ct)
        {
            Checks++;
            Assert.Equal(expected, target);
            return Task.FromResult(Active);
        }

        public Task<Guid?> FindChannelAsync(WhatsAppInbox? inbox, Guid chatId, CancellationToken ct) => throw new NotSupportedException();

        public Task<WhatsAppInbox?> FindLinkedBusinessInboxAsync(StoredFileReadTarget target, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<WhatsAppDueChatMediaTargetsRow> FindDueChatMediaTargetsAsync(DateTime dueBeforeUtc, CancellationToken ct) =>
            throw new NotSupportedException();
    }

    private sealed class FileReader : IStoredFileReader
    {
        public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct) =>
            Task.FromResult<StoredFileReadRow?>(new("chat-file", null, FileMediaTypes.AudioMpeg, "note.mp3"));
    }

    private sealed class Storage(Action onOpen) : IFileStore
    {
        public MemoryStream Content { get; } = new([42]);

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
        {
            Assert.Equal("chat-file", storageKey);
            onOpen();
            return Task.FromResult<Stream?>(Content);
        }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken ct) => throw new NotSupportedException();

        public Task DeleteAsync(string storageKey, CancellationToken ct) => throw new NotSupportedException();
    }
}
