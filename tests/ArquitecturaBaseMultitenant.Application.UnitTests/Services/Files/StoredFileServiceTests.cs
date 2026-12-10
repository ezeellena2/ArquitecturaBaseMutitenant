using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Persistence;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Application.Services.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Results;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Application.UnitTests.Services.Files;

public sealed class StoredFileServiceTests
{
    private const string Use = "test:record";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly StoredFileReadRow Row = new("original-key", "thumbnail-key", FileMediaTypes.Png, "entrada\u202e.exe");

    [Theory]
    [InlineData(StoredFileVariant.Content, "original-key", FileMediaTypes.Png, "entrada.png")]
    [InlineData(StoredFileVariant.Thumbnail, "thumbnail-key", FileMediaTypes.Jpeg, "entrada.jpg")]
    public async Task Opens_the_authorized_variant_and_hands_off_the_stream_after_rechecking(
        StoredFileVariant variant, string key, string mediaType, string name)
    {
        var target = Target();
        var policy = new Policy();
        var reader = new Reader();
        var store = new Store();
        var result = await Service(reader, store, policy).OpenAsync(Use, target, variant, Ct);

        Assert.True(result.IsSuccess);
        await using var content = result.Value.Content;
        Assert.Same(store.Content, content);
        Assert.True(content.CanRead);
        Assert.Equal(mediaType, result.Value.MediaType);
        Assert.Equal(name, result.Value.FileName);
        Assert.Equal(StoredFileDelivery.Inline, result.Value.Delivery);
        Assert.Equal(key, Assert.Single(store.Opened));
        Assert.Equal([target, target], policy.Checked);
        Assert.Equal([(Use, target.FileId), (Use, target.FileId)], reader.Lookups);
    }

    [Fact]
    public async Task Unauthorized_target_is_rejected_without_fetching_metadata_or_opening_storage()
    {
        var policy = new Policy { FirstAllowed = false };
        var reader = new Reader();
        var store = new Store();
        var result = await Service(reader, store, policy).OpenAsync(Use, Target(), StoredFileVariant.Content, Ct);

        Assert.Equal(policy.NotFound.Code, result.Error.Code);
        Assert.Empty(reader.Lookups);
        Assert.Empty(store.Opened);
    }

    [Theory]
    [InlineData("permission")]
    [InlineData("release")]
    [InlineData("replacement")]
    public async Task Loss_of_access_or_file_identity_after_open_closes_the_stream_and_returns_the_same_404(string change)
    {
        var policy = new Policy { StillAllowed = change != "permission" };
        var reader = new Reader { Current = change == "replacement" ? Row with { StorageKey = "different-key" } : null };
        var store = new Store();
        var result = await Service(reader, store, policy).OpenAsync(Use, Target(), StoredFileVariant.Content, Ct);

        Assert.Equal(policy.NotFound.Code, result.Error.Code);
        Assert.Equal("original-key", Assert.Single(store.Opened));
        Assert.False(store.Content.CanRead);
    }

    [Fact]
    public async Task Cancellation_during_revalidation_closes_the_stream_before_propagating()
    {
        var policy = new Policy { CancelRecheck = true };
        var store = new Store();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Service(new Reader(), store, policy).OpenAsync(Use, Target(), StoredFileVariant.Content, Ct));
        Assert.False(store.Content.CanRead);
    }

    [Fact]
    public async Task Missing_thumbnail_or_storage_object_returns_the_use_specific_404()
    {
        var policy = new Policy();
        var store = new Store { Exists = false };
        var reader = new Reader { Initial = Row with { ThumbnailKey = null } };
        var service = Service(reader, store, policy);
        Assert.Equal(policy.NotFound.Code, (await service.OpenAsync(Use, Target(), StoredFileVariant.Thumbnail, Ct)).Error.Code);
        Assert.Empty(store.Opened);
        Assert.Equal(policy.NotFound.Code, (await Service(new Reader(), store, new Policy())
            .OpenAsync(Use, Target(), StoredFileVariant.Content, Ct)).Error.Code);
        Assert.Equal("original-key", Assert.Single(store.Opened));
    }

    private static StoredFileReadTarget Target() => new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static StoredFileService Service(Reader reader, Store store, Policy policy) =>
        new(reader, store, [policy], new FakeTimeProvider(), NullLogger<StoredFileService>.Instance);

    private sealed class Policy : IFileUseContributor, IStoredFileReadPolicy
    {
        public bool FirstAllowed { get; init; } = true;
        public bool StillAllowed { get; init; } = true;
        public bool CancelRecheck { get; init; }
        public List<StoredFileReadTarget> Checked { get; } = [];
        public Error NotFound { get; } = Error.NotFound("Testing.Record.FileNotFound", "File not found.");
        public IReadOnlyList<FileUseDefinition> Uses =>
            [new(Use, new Dictionary<string, long?>(), CreateImageThumbnail: true) { ReadPolicy = this }];

        public Task<bool> CanReadAsync(StoredFileReadTarget target, CancellationToken ct)
        {
            Checked.Add(target);
            if (Checked.Count == 1) return Task.FromResult(FirstAllowed);
            if (CancelRecheck) throw new OperationCanceledException(ct);
            return Task.FromResult(StillAllowed);
        }

        public StoredFileDelivery DeliveryFor(string verifiedMediaType) => StoredFileDelivery.Inline;
    }

    private sealed class Reader : IStoredFileReader
    {
        public StoredFileReadRow? Initial { get; init; } = Row;
        public StoredFileReadRow? Current { get; init; } = Row;
        public List<(string Use, Guid FileId)> Lookups { get; } = [];

        public Task<StoredFileReadRow?> FindActiveAsync(string use, Guid fileId, CancellationToken ct)
        {
            Lookups.Add((use, fileId));
            return Task.FromResult(Lookups.Count == 1 ? Initial : Current);
        }
    }

    private sealed class Store : IFileStore
    {
        public MemoryStream Content { get; } = new([42]);
        public List<string> Opened { get; } = [];
        public bool Exists { get; init; } = true;

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
        {
            Opened.Add(storageKey);
            return Task.FromResult<Stream?>(Exists ? Content : null);
        }

        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task DeleteAsync(string storageKey, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
