using System.Buffers.Binary;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>Prueba el recorrido local de los bytes con un permiso ficticio, sin publicar un archivo ni consultar un proveedor.</summary>
public sealed partial class LocalVideoSanitizerTests
{
    [Fact]
    public async Task Resuming_at_64_percent_stores_only_the_verified_video_without_location()
    {
        var tools = Tools();
        var pattern = await PatternAsync(tools, audio: false);
        var tags = await ReadTagsAsync(tools, pattern);
        Assert.Contains(Location, tags);
        const int first = 4 * 1024 * 1024;
        // Una caja libre de MP4 completa el tamaño para cortar exactamente al final de la primera parte.
        var bytes = new byte[first * 100 / 64];
        pattern.CopyTo(bytes, 0);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(pattern.Length), bytes.Length - pattern.Length);
        "free"u8.CopyTo(bytes.AsSpan(pattern.Length + 4));
        var root = Directory.CreateTempSubdirectory("s3-resume-");
        try
        {
            var store = new LocalFileStore(Options.Create(new LocalFileStoreOptions { RootPath = root.FullName }));
            var clock = new FakeTimeProvider();
            var owner = new FileUploadOwner(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "test:video");
            var grant = new FileUploadGrant(Guid.CreateVersion7(), owner, bytes.Length, FileMediaTypes.VideoMp4,
                clock.GetUtcNow().UtcDateTime.AddMinutes(1));
            Task<FileUploadGrant?> Current(CancellationToken _) => Task.FromResult<FileUploadGrant?>(grant);
            var uploader = new LocalFileUploadGrants(store, clock);
            var intake = new FileIntake(store, store, PdfInspectionTestFactory.CreateInspector(), [new VideoUse()], new Scope(owner.TenantId));
            var assembler = new LocalVideoAssembler(store, new LocalVideoSanitizer(tools), intake, clock);
            await using var start = new MemoryStream(bytes, 0, first, writable: false);
            var head = await uploader.StageAsync(grant, 0, start, Current, Ct);
            Assert.NotNull(head);
            var incomplete = new VideoUploadParts(grant, [head], bytes.Length, TimeSpan.FromMinutes(5));
            Assert.Null(await assembler.PrepareAsync(incomplete, Current, Ct));

            var next = grant with { GrantId = Guid.CreateVersion7() };
            Assert.Equal(grant, uploader.Resolve(next, grant));
            await using var end = new MemoryStream(bytes, first, bytes.Length - first, writable: false);
            var tail = await uploader.StageAsync(grant, 1, end, Current, Ct);
            Assert.NotNull(tail);
            var ready = await assembler.PrepareAsync(incomplete with { Blocks = [head, tail] }, Current, Ct);
            Assert.NotNull(ready);
            Assert.Equal(owner.TenantId, ready.OrganizationId);
            Assert.Equal(grant.MediaType, ready.MediaType);
            Assert.NotEqual(head.StorageKey, ready.StorageKey);
            Assert.NotEqual(tail.StorageKey, ready.StorageKey);
            await VerifyStoredVideoAsync(store, tools, ready);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    private static async Task VerifyStoredVideoAsync(LocalFileStore store, string tools, VerifiedFile ready)
    {
        await using var stored = await store.OpenReadAsync(ready.StorageKey, Ct);
        Assert.NotNull(stored);
        using var copy = new MemoryStream();
        await stored.CopyToAsync(copy, Ct);
        Assert.Equal(ready.ByteLength, copy.Length);
        var video = copy.ToArray();
        Assert.DoesNotContain("location", await ReadTagsAsync(tools, video), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Marker, Encoding.ASCII.GetString(video));
        await DecodeAsync(tools, video);
    }

    private sealed class Scope(Guid id) : ITenantContext
    {
        public Guid? TenantId => id;
        public TenantKind? TenantKind => Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => id;
    }

    private sealed class VideoUse : IFileUseContributor
    {
        public IReadOnlyList<FileUseDefinition> Uses { get; } =
            [new("test:video", new Dictionary<string, long?> { [FileMediaTypes.VideoMp4] = null }, false)];
    }
}
