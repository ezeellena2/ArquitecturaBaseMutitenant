using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>Permisos reservados por el servidor y partes privadas locales, con reloj controlado y datos ficticios.</summary>
public sealed class FileUploadGrantTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider clock = new();
    private readonly string root = Directory.CreateTempSubdirectory("s3-subida-").FullName;
    private readonly FileUploadOwner owner = new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "helpdesk:video");
    private readonly LocalFileStore store;
    private readonly LocalFileUploadGrants grants;

    public FileUploadGrantTests()
    {
        store = new(Options.Create(new LocalFileStoreOptions { RootPath = root }));
        grants = new LocalFileUploadGrants(store, clock);
    }

    private FileUploadGrant Reserved(long size = 3) => new(Guid.CreateVersion7(), owner, size,
        FileMediaTypes.VideoMp4, clock.GetUtcNow().UtcDateTime.AddMinutes(1));

    [Fact]
    public void Replay_uses_the_current_reservation_and_renewal_never_inherits_parts()
    {
        var first = Reserved();
        var next = Reserved();
        Assert.Same(first, grants.Resolve(next, first));
        Assert.Null(grants.Resolve(next with { Owner = owner with { PeriodId = Guid.CreateVersion7() } }, first));
        Assert.Null(grants.Resolve(next with { ByteLength = 2 }, first));
        Assert.Null(grants.Resolve(next with { MediaType = FileMediaTypes.Png }, first));
        clock.Advance(TimeSpan.FromMinutes(1));
        var renewal = Reserved();
        Assert.Null(grants.Resolve(renewal with { GrantId = first.GrantId }, first));
        Assert.Same(renewal, grants.Resolve(renewal, first));
        var finished = first with { CompletedFileId = Guid.CreateVersion7() };
        Assert.Same(finished, grants.Resolve(renewal, finished));
    }

    [Fact]
    public async Task Blocks_start_at_zero_and_the_last_part_must_have_its_exact_length()
    {
        var grant = Reserved(4 * 1024 * 1024 + 3);
        Assert.Same(grant, grants.Resolve(grant, null));
        Assert.Equal(4 * 1024 * 1024, grant.BlockLength(0));
        Assert.Equal(3, grant.BlockLength(1));
        Assert.Null(grant.BlockLength(2));
        Assert.Null(grant.BlockLength(-1));
        Assert.Null(grant.BlockLength(int.MaxValue));
        async Task<FileUploadBlock?> PutAsync(byte[] bytes)
        {
            await using var input = new MemoryStream(bytes);
            return await grants.StageAsync(grant, 1, input, _ => Task.FromResult<FileUploadGrant?>(grant), Ct);
        }

        Assert.Null(await PutAsync([1, 2]));
        Assert.Null(await PutAsync([1, 2, 3, 4]));
        var block = await PutAsync([1, 2, 3]);
        Assert.NotNull(block);
        Assert.True(block.BelongsTo(grant));
        Assert.False(block.BelongsTo(Reserved(grant.ByteLength)));
        await using var saved = await store.OpenReadAsync(block.StorageKey, Ct);
        Assert.NotNull(saved);
        Assert.Equal(3, saved.Length);
        Assert.Equal(1, saved.ReadByte());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Losing_the_period_or_expiring_during_a_block_leaves_nothing_to_attach(bool expire)
    {
        var grant = Reserved();
        var checks = 0;
        Task<FileUploadGrant?> CurrentAsync(CancellationToken ct)
        {
            if (++checks == 2)
            {
                if (expire) clock.Advance(TimeSpan.FromMinutes(1));
                else return Task.FromResult<FileUploadGrant?>(grant with { Owner = owner with { PeriodId = Guid.CreateVersion7() } });
            }
            return Task.FromResult<FileUploadGrant?>(grant);
        }

        await using var input = new MemoryStream([1, 2, 3]);
        Assert.Null(await grants.StageAsync(grant, 0, input, CurrentAsync, Ct));
        Assert.Equal(2, checks);
        Assert.Empty(Directory.EnumerateFiles(root));
    }

    [Fact]
    public async Task An_already_completed_or_replaced_reservation_never_consumes_the_body()
    {
        var grant = Reserved();
        var completed = grant with { CompletedFileId = Guid.CreateVersion7() };
        await using var stream = new MemoryStream([1, 2, 3]);
        Assert.Null(await grants.StageAsync(completed, 0, stream, _ => Task.FromResult<FileUploadGrant?>(completed), Ct));
        Assert.Null(await grants.StageAsync(grant, 0, stream, _ => Task.FromResult<FileUploadGrant?>(Reserved()), Ct));
        Assert.Null(await grants.StageAsync(grant, 0, stream, _ => Task.FromResult<FileUploadGrant?>(null), Ct));
        Assert.Equal(0, stream.Position);
        Assert.Empty(Directory.EnumerateFiles(root));
    }

    public void Dispose() => Directory.Delete(root, true);
}
