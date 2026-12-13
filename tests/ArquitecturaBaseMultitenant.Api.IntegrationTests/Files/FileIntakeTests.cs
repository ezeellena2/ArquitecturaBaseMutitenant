using System.Security.Cryptography;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Files;
using ArquitecturaBaseMultitenant.Application.Interfaces.Integrations.Request;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Domain.Tenancy;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using Microsoft.Extensions.Options;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

public sealed class FileIntakeTests : IDisposable
{
    private const string Use = "test:files";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Exceeding_the_limit_reads_only_one_extra_byte_and_writes_nothing_to_the_store()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        using var text = new NonSeekableFile(new byte[256]);
        var result = await intake.IntakeAsync(Use, text, new DeclaredFile("a.txt"), 12, Ct);
        Assert.Equal(FileIntakeRejection.TooLarge, result.Rejection);
        Assert.Equal(13, text.TotalRead);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task One_journal_keeps_organization_and_platform_distinct_from_legacy_attachments()
    {
        var store = Store();
        var organization = Guid.CreateVersion7();
        var bytes = "Texto válido"u8.ToArray();
        using var body = new NonSeekableFile(bytes);
        var declared = new DeclaredFile("Borrador.exe", null, bytes.Length, Convert.ToBase64String(SHA256.HashData(bytes)));
        var intake = Intake(store, organization);
        var result = await intake.IntakeAsync(Use, body, declared, 32, Ct);
        Assert.NotNull(result.File);
        Assert.Equal(FileMediaTypes.PlainText, result.File.MediaType);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), result.File.Sha256);
        Assert.Equal(declared.Name, result.File.FileName);
        Assert.Equal("Borrador.txt", FileNamePolicy.ForDownload(result.File.FileName, result.File.MediaType, "archivo"));

        using var second = new MemoryStream(bytes);
        var platformIntake = Intake(store, null);
        var platform = await platformIntake.IntakeAsync(Use, second, declared, 32, Ct);
        Assert.NotNull(platform.File);
        using var assistant = new MemoryStream(bytes);
        var legacy = await store.PutAsync(new FileObject(Guid.CreateVersion7(), FileMediaTypes.PlainText, bytes.Length, "assistant"), assistant, Ct);

        var cutoff = DateTime.UnixEpoch.AddYears(100);
        var journal = await store.ListUnconfirmedFilesAsync(cutoff, Ct);
        Assert.Equal(2, journal.Count);
        Assert.Contains(new UnconfirmedFile(result.File.StorageKey, organization), journal);
        Assert.Contains(new UnconfirmedFile(platform.File.StorageKey, null), journal);
        Assert.Equal([legacy.StorageKey], await store.ListUnconfirmedAsync("assistant", cutoff, Ct));

        await intake.ConfirmAsync(result.File, Ct);
        await platformIntake.DiscardAsync(platform.File, Ct);
        Assert.Empty(await store.ListUnconfirmedFilesAsync(cutoff, Ct));
        Assert.Null(await store.OpenReadAsync(platform.File.StorageKey, Ct));
        await using var saved = await store.OpenReadAsync(result.File.StorageKey, Ct);
        Assert.NotNull(saved);
        using var reader = new StreamReader(saved, Encoding.UTF8, leaveOpen: true);
        Assert.Equal("Texto válido", await reader.ReadToEndAsync(Ct));
    }

    [Fact]
    public async Task Leaving_a_full_journal_page_untouched_does_not_hide_the_next_page()
    {
        var store = Store();
        var organization = Guid.CreateVersion7();
        using var body = new MemoryStream([1]);
        for (var index = 0; index <= StoredFileCleanupPolicy.BatchSize; index++)
        {
            body.Position = 0;
            await store.PutAsync(new FileObject(Guid.CreateVersion7(), FileMediaTypes.PlainText, body.Length,
                FileJournal.Category, organization), body, Ct);
        }

        var pages = new List<IReadOnlyList<UnconfirmedFile>>();
        await foreach (var page in store.ReadUnconfirmedFilePagesAsync(DateTime.UnixEpoch.AddYears(100), Ct))
            pages.Add(page);

        Assert.Equal([StoredFileCleanupPolicy.BatchSize, 1], pages.Select(page => page.Count));
        Assert.Equal(StoredFileCleanupPolicy.BatchSize + 1, pages.SelectMany(page => page).Distinct().Count());
    }

    [Fact]
    public async Task Provider_mime_length_and_hash_cannot_override_verified_content()
    {
        var intake = Intake(Store(), Guid.CreateVersion7());
        var data = "Documento"u8.ToArray();
        using var input = new MemoryStream(data);
        var invalidHash = await intake.IntakeAsync(Use, input, new DeclaredFile("foto.jpg", Sha256: new string('0', 64)), 50, Ct);
        Assert.Equal(FileIntakeRejection.HashMismatch, invalidHash.Rejection);
        input.Position = 0;
        var invalidLength = await intake.IntakeAsync(Use, input, new DeclaredFile("foto.jpg", ByteLength: 3), 50, Ct);
        Assert.Equal(FileIntakeRejection.InvalidLength, invalidLength.Rejection);
        input.Position = 0;
        var invalidType = await intake.IntakeAsync(Use, input, new DeclaredFile("foto.jpg", FileMediaTypes.Jpeg), 50, Ct);
        Assert.Equal(FileIntakeRejection.UnsupportedType, invalidType.Rejection);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task If_the_thumbnail_is_cancelled_after_saving_the_original_the_store_is_empty()
    {
        var store = Store();
        var intake = new FileIntake(new FailingThumbnailStore(store), store, PdfInspectionTestFactory.CreateInspector(), [new FileUse()], new Scope(null));
        using var bitmap = new SKBitmap(20, 20);
        bitmap.Erase(SKColors.Coral);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var body = png.AsStream();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            intake.IntakeAsync(Use, body, new DeclaredFile("imagen.png"), 8192, Ct));
        Assert.Empty(await store.ListUnconfirmedFilesAsync(DateTime.UnixEpoch.AddYears(100), Ct));
        Assert.Empty(Directory.EnumerateFiles(root));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private LocalFileStore Store() => new(Options.Create(new LocalFileStoreOptions { RootPath = root }));

    private static FileIntake Intake(LocalFileStore store, Guid? scope) =>
        new(store, store, PdfInspectionTestFactory.CreateInspector(), [new FileUse()], new Scope(scope));

    private sealed class FileUse : IFileUseContributor
    {
        public IReadOnlyList<FileUseDefinition> Uses { get; } =
            [new(Use, new Dictionary<string, long?> { [FileMediaTypes.PlainText] = 64, [FileMediaTypes.Png] = null }, true)];
    }

    private sealed class FailingThumbnailStore(IFileStore inner) : IFileStore
    {
        public Task<StoredObject> PutAsync(FileObject file, Stream content, CancellationToken ct) =>
            file.MediaType == FileMediaTypes.Jpeg
                ? Task.FromException<StoredObject>(new OperationCanceledException())
                : inner.PutAsync(file, content, ct);

        public Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct) => inner.OpenReadAsync(storageKey, ct);
        public Task DeleteAsync(string storageKey, CancellationToken ct) => inner.DeleteAsync(storageKey, ct);
    }

    private sealed class Scope(Guid? id) : ITenantContext
    {
        public Guid? TenantId => id;
        public TenantKind? TenantKind => id is null ? null : Domain.Tenancy.TenantKind.Business;
        public Guid RequiredTenantId => id!.Value;
    }

    private sealed class NonSeekableFile(byte[] bytes) : MemoryStream(bytes)
    {
        public int TotalRead { get; private set; }
        public override bool CanSeek => false;
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Read(buffer.Span);
            TotalRead += count;
            return ValueTask.FromResult(count);
        }
    }
}
