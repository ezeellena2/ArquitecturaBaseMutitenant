using System.Text.Json;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

/// <summary>Prueba el ensamble en disco privado con un saneador y una entrada final simulados. No procesa video de una persona.</summary>
public sealed class LocalVideoAssemblerTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private const int Chunk = 4 * 1024 * 1024;
    private readonly string root = Directory.CreateTempSubdirectory("s3-ensamble-").FullName;
    private readonly FakeTimeProvider clock = new();
    private readonly LocalFileStore store;
    private FileUploadGrant grant;
    private readonly Inspector inspector = new();
    private readonly Intake intake = new();
    private bool revoked;

    public LocalVideoAssemblerTests()
    {
        store = new(Options.Create(new LocalFileStoreOptions { RootPath = root }));
        grant = new(Guid.CreateVersion7(), new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), "helpdesk:video"),
            Chunk + 2, "video/mp4", clock.GetUtcNow().UtcDateTime.AddMinutes(1));
    }

    [Fact]
    public async Task Ordered_parts_reach_the_inspector_but_only_clean_bytes_reach_intake()
    {
        var parts = await PartsAsync();
        var file = await PrepareAsync(parts);
        Assert.NotNull(file);
        Assert.Equal(1, inspector.Calls);
        Assert.Equal(1, intake.Calls);
        Assert.False(intake.Discarded);
        Assert.Equal(grant.Owner.TenantId, file.OrganizationId);
    }

    [Theory]
    [InlineData("video/quicktime")]
    [InlineData("video/webm")]
    public async Task Another_accepted_format_is_stored_as_the_same_clean_mp4(string mediaType)
    {
        grant = grant with { MediaType = mediaType };
        inspector.MediaType = mediaType;
        var file = await PrepareAsync(await PartsAsync());
        Assert.Equal("video/mp4", file?.MediaType);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("mixed")]
    [InlineData("repeated")]
    [InlineData("swapped")]
    [InlineData("deleted")]
    [InlineData("length")]
    [InlineData("limit")]
    public async Task A_bad_manifest_or_changed_length_is_rejected_before_inspection(string issue)
    {
        var parts = await PartsAsync(issue == "length" ? 3 : 2);
        switch (issue)
        {
            case "missing": parts = [parts[0]]; break;
            case "mixed": parts[1] = parts[1] with { GrantId = Guid.CreateVersion7() }; break;
            case "repeated": parts[1] = parts[1] with { StorageKey = parts[0].StorageKey }; break;
            case "swapped": Array.Reverse(parts); break;
            case "deleted": await store.DeleteAsync(parts[1].StorageKey, Ct); break;
        }
        Assert.Null(await PrepareAsync(parts, issue == "limit" ? Chunk : grant.ByteLength));
        Assert.Equal(0, inspector.Calls);
        Assert.Equal(0, intake.Calls);
    }

    [Theory]
    [InlineData("unsupported")]
    [InlineData("too-long")]
    [InlineData("revoked")]
    [InlineData("expired")]
    public async Task Unverified_or_stale_content_never_reaches_intake(string issue)
    {
        var parts = await PartsAsync();
        switch (issue)
        {
            case "unsupported": inspector.Duration = null; break;
            case "too-long": inspector.Duration = TimeSpan.FromMinutes(5).Add(TimeSpan.FromTicks(1)); break;
            case "revoked": inspector.After = () => revoked = true; break;
            case "expired": inspector.After = () => clock.Advance(TimeSpan.FromMinutes(1)); break;
        }
        Assert.Null(await PrepareAsync(parts));
        Assert.Equal(1, inspector.Calls);
        Assert.Equal(0, intake.Calls);
    }

    [Fact]
    public async Task Revocation_after_intake_discards_the_uncommitted_file()
    {
        var parts = await PartsAsync();
        intake.After = () => revoked = true;
        Assert.Null(await PrepareAsync(parts));
        Assert.True(intake.Discarded);
    }

    private Task<VerifiedFile?> PrepareAsync(FileUploadBlock[] parts, long maxBytes = Chunk + 2)
    {
        var assembler = new LocalVideoAssembler(store, inspector, intake, clock);
        intake.TenantId = grant.Owner.TenantId;
        return assembler.PrepareAsync(new(grant, parts, maxBytes, TimeSpan.FromMinutes(5)),
            _ => Task.FromResult(revoked ? null : grant), Ct);
    }

    private async Task<FileUploadBlock[]> PartsAsync(int tail = 2)
    {
        async Task<FileUploadBlock> SaveAsync(int index, byte[] bytes)
        {
            await using var data = new MemoryStream(bytes);
            var saved = await store.PutAsync(new FileObject(grant.GrantId, grant.MediaType, bytes.Length), data, Ct);
            return new(grant.GrantId, index, grant.BlockLength(index)!.Value, saved.StorageKey);
        }
        return [await SaveAsync(0, new byte[Chunk]), await SaveAsync(1, new byte[tail])];
    }

    public void Dispose() => Directory.Delete(root, true);

    private sealed class Inspector : IVideoSanitizer
    {
        public VideoToolStatus Status => VideoToolStatus.Ready;
        public string MediaType { get; set; } = "video/mp4";
        public int Calls { get; private set; }
        public TimeSpan? Duration { get; set; } = TimeSpan.FromMinutes(5);
        public Action? After { get; set; }

        public async Task<TimeSpan?> SanitizeAsync(Stream source, Stream clean, string mediaType, long maxBytes, CancellationToken ct)
        {
            Calls++;
            Assert.Equal(0, source.Position);
            Assert.Equal(Chunk + 2, source.Length);
            Assert.Equal(MediaType, mediaType);
            await clean.WriteAsync("clean"u8.ToArray(), ct);
            After?.Invoke();
            return Duration;
        }
    }

    private sealed class Intake : IFileIntake
    {
        public Guid TenantId { get; set; }

        public int Calls { get; private set; }
        public bool Discarded { get; private set; }
        public Action? After { get; set; }

        public async Task<FileIntakeResult> IntakeAsync(string use, Stream content, DeclaredFile declared, long limit, CancellationToken ct)
        {
            Calls++;
            Assert.Equal(5, content.Length);
            var bytes = new byte[5];
            await content.ReadExactlyAsync(bytes, ct);
            Assert.Equal("clean"u8.ToArray(), bytes);
            After?.Invoke();
            return FileIntakeResult.Accepted(new(use, "private", null, declared.Name, declared.MediaType!,
                content.Length, "test", null, null, TenantId));
        }

        public Task DiscardAsync(VerifiedFile file, CancellationToken ct)
        {
            Discarded = true;
            return Task.CompletedTask;
        }

        public Task ConfirmAsync(VerifiedFile file, CancellationToken ct) => throw new NotSupportedException();
        public Task<VerifiedFile> StoreDataExportAsync(Func<Utf8JsonWriter, CancellationToken, Task> write, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
