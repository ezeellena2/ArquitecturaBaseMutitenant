using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using OpenMcdf;
using PdfSharp.Pdf;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

public sealed class FileContentInspectorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FileContentInspector inspector = PdfInspectionTestFactory.CreateInspector();

    [Theory]
    [InlineData("word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", FileMediaTypes.WordOpenXml)]
    [InlineData("xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", FileMediaTypes.ExcelOpenXml)]
    [InlineData("ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", FileMediaTypes.PowerPointOpenXml)]
    public async Task Open_xml_requires_the_declared_main_part(string part, string contentType, string mediaType)
    {
        using var valid = OfficeArchive(part, contentType);
        using var noPart = OfficeArchive(part, contentType, addPart: false);
        using var malformed = OfficeArchive(part, contentType, mainXml: ValidOfficeRoot(part) + "<unfinished");
        using var wrongType = OfficeArchive(part, contentType, mainXml: "<document />");
        Assert.Equal(mediaType, (await inspector.InspectAsync(valid, Ct))?.MediaType);
        Assert.Null(await inspector.InspectAsync(noPart, Ct));
        Assert.Null(await inspector.InspectAsync(malformed, Ct));
        Assert.Null(await inspector.InspectAsync(wrongType, Ct));
    }

    [Fact]
    public async Task Office_manifest_is_bounded()
    {
        using var large = OfficeArchive("word/document.xml",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", padding: 65_537);
        Assert.Null(await inspector.InspectAsync(large, Ct));
    }

    [Theory]
    [InlineData("WordDocument", FileMediaTypes.Word)]
    [InlineData("Workbook", FileMediaTypes.Excel)]
    [InlineData("PowerPoint Document", FileMediaTypes.PowerPoint)]
    public async Task Compound_documents_are_identified_by_their_streams(string part, string mediaType)
    {
        using var valid = CompoundArchive(part);
        Assert.Equal(mediaType, (await inspector.InspectAsync(valid, Ct))?.MediaType);
        Assert.True(valid.CanRead);
    }

    [Fact]
    public async Task Damaged_and_encrypted_compound_documents_are_rejected()
    {
        using var encrypted = CompoundArchive("EncryptionInfo", "EncryptedPackage", "WordDocument");
        using var damaged = new MemoryStream([0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1, 0, 0]);
        Assert.Null(await inspector.InspectAsync(encrypted, Ct));
        Assert.Null(await inspector.InspectAsync(damaged, Ct));
    }

    [Theory]
    [InlineData("WordDocument")]
    [InlineData("Workbook")]
    [InlineData("PowerPoint Document")]
    public async Task Passwords_on_older_office_formats_are_rejected(string part)
    {
        using var document = CompoundArchive(true, part);
        Assert.Null(await inspector.InspectAsync(document, Ct));
    }

    [Fact]
    public async Task Text_must_be_utf8_without_nul()
    {
        using var valid = new MemoryStream(Encoding.UTF8.GetBytes("Año próximo"));
        using var binary = new MemoryStream([0x41, 0x00, 0x42]);
        using var invalidUtf8 = new MemoryStream([0xff, 0xfe]);
        Assert.Equal(FileMediaTypes.PlainText, (await inspector.InspectAsync(valid, Ct))?.MediaType);
        Assert.Null(await inspector.InspectAsync(binary, Ct));
        Assert.Null(await inspector.InspectAsync(invalidUtf8, Ct));
    }

    [Fact]
    public async Task Private_buffer_can_be_read_through_its_handle_and_is_removed_when_closed()
    {
        var bytes = "%PDF-1.7\n"u8.ToArray();
        var actual = new byte[bytes.Length];
        string path;
        await using (var file = PrivateFileBuffer.Create())
        {
            path = file.Name;
            if (!OperatingSystem.IsWindows()) Assert.False(File.Exists(path));
            await file.WriteAsync(bytes, Ct);
            file.Position = 0;
            await file.ReadExactlyAsync(actual, Ct);
        }
        Assert.Equal(bytes, actual);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task Pdf_requires_a_readable_document_without_encryption()
    {
        using var plain = Pdf(password: null);
        using var encrypted = Pdf("privado");
        using var truncated = new MemoryStream("%PDF-1.7\n"u8.ToArray());
        Assert.Equal(FileMediaTypes.Pdf, (await inspector.InspectAsync(plain, Ct))?.MediaType);
        Assert.Null(await inspector.InspectAsync(encrypted, Ct));
        Assert.Null(await inspector.InspectAsync(truncated, Ct));
        Assert.True(plain.CanRead);
    }

    [Fact]
    public async Task Private_review_can_keep_a_password_pdf_without_reading_it()
    {
        using var encrypted = Pdf("prueba-protegida");
        Assert.Null(await inspector.InspectAsync(encrypted, Ct));
        Assert.Equal(FileMediaTypes.Pdf, (await inspector.InspectForPrivateDocumentReviewAsync(encrypted, Ct))?.MediaType);
        encrypted.Position = 0;
        var reader = PdfInspectionTestFactory.CreateReader();
        var protectedPdf = await reader.InspectAsync(encrypted, Ct);
        Assert.Equal(PdfInspectionKind.RequiresPassword, protectedPdf.Kind);
        Assert.Equal(0, protectedPdf.PageCount);

        using var restricted = Pdf(password: null, ownerPassword: "sólo-restricciones");
        Assert.Null(await inspector.InspectAsync(restricted, Ct));
        Assert.Equal(FileMediaTypes.Pdf, (await inspector.InspectForPrivateDocumentReviewAsync(restricted, Ct))?.MediaType);
        restricted.Position = 0;
        var pages = await reader.InspectAsync(restricted, Ct);
        Assert.Equal(PdfInspectionKind.RestrictionsOnly, pages.Kind);
        Assert.Equal(1, pages.PageCount);

        using var truncated = new MemoryStream("%PDF-1.7\n"u8.ToArray());
        Assert.Null(await inspector.InspectForPrivateDocumentReviewAsync(truncated, Ct));
    }

    [Fact]
    public async Task A_failed_worker_cannot_accept_a_pdf()
    {
        using var plain = Pdf(password: null);
        plain.Position = 0;
        var failingWorker = new BoundedPdfReader(typeof(PdfDocument).Assembly.Location);
        Assert.Equal(PdfInspectionKind.Invalid, (await failingWorker.InspectAsync(plain, Ct)).Kind);
        Assert.True(plain.CanRead);
    }

    [Fact]
    public async Task The_deadline_interrupts_the_pipe_and_leaves_room_for_the_next_pdf()
    {
        using var stalled = new StalledPdfInput();
        var bounded = PdfInspectionTestFactory.CreateReader(TimeSpan.FromSeconds(3));
        Assert.Equal(PdfInspectionKind.LimitExceeded, (await bounded.InspectAsync(stalled, Ct)).Kind);
        Assert.True(stalled.Started);
        Assert.True(stalled.CanRead);

        using var plain = Pdf(password: null);
        Assert.Equal(FileMediaTypes.Pdf, (await inspector.InspectAsync(plain, Ct))?.MediaType);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Only_private_document_review_retains_a_pdf_whose_inspection_exceeded_its_limit(bool privateReview)
    {
        using var stalled = new StalledPdfInput(provideHeader: true);
        var bounded = new FileContentInspector(PdfInspectionTestFactory.CreateReader(TimeSpan.FromSeconds(3)));

        var inspection = privateReview
            ? await bounded.InspectForPrivateDocumentReviewAsync(stalled, Ct)
            : await bounded.InspectAsync(stalled, Ct);

        Assert.True(stalled.Started);
        Assert.Equal(privateReview ? FileMediaTypes.Pdf : null, inspection?.MediaType);
    }

    [Theory]
    [InlineData("isom", "soun", FileMediaTypes.AudioMp4)]
    [InlineData("mp42", "vide", FileMediaTypes.VideoMp4)]
    [InlineData("3gp5", "vide", FileMediaTypes.Video3Gpp)]
    [InlineData("qt  ", "vide", null)]
    public async Task Iso_media_type_comes_from_the_container_and_track(string brand, string track, string? expected)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(brand, header);
        var handler = new byte[12];
        Encoding.ASCII.GetBytes(track, handler.AsSpan(8));
        var tracks = Box("moov", Box("trak", Box("mdia", Box("hdlr", handler))));
        using var input = new MemoryStream([.. Box("ftyp", header), .. tracks]);
        Assert.Equal(expected, (await inspector.InspectAsync(input, Ct))?.MediaType);
    }

    [Fact]
    public async Task Image_limits_are_checked_before_decoding_and_a_small_thumbnail_is_jpeg()
    {
        using var oversized = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAQAEAAAABCAIAAAAyoyvgAAAAC0lEQVR4nGNgAAIAAAUAAen63NgAAAAASUVORK5CYII="));
        Assert.Null(await inspector.InspectAsync(oversized, Ct));
        Assert.Null(await inspector.CreateThumbnailAsync(oversized, TestContext.Current.CancellationToken));

        using var bitmap = new SKBitmap(480, 240);
        bitmap.Erase(SKColors.Blue);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var image = png.AsStream();
        Assert.Equal(480, (await inspector.InspectAsync(image, Ct))?.Width);
        await using var thumbnail = await inspector.CreateThumbnailAsync(image, TestContext.Current.CancellationToken);
        Assert.NotNull(thumbnail);
        var thumbnailInfo = Assert.IsType<ArquitecturaBaseMultitenant.Application.Models.Files.FileContentInspection>(
            await inspector.InspectAsync(thumbnail, Ct));
        Assert.Equal(FileMediaTypes.Jpeg, thumbnailInfo.MediaType);
        Assert.Equal(320, thumbnailInfo.Width);
        Assert.Equal(160, thumbnailInfo.Height);
    }

    [Fact]
    public async Task Jpeg_thumbnail_respects_the_orientation_of_the_original()
    {
        using var bitmap = new SKBitmap(480, 240);
        bitmap.Erase(SKColors.CadetBlue);
        using var jpeg = bitmap.Encode(SKEncodedImageFormat.Jpeg, 90);
        var original = jpeg.ToArray();
        using var portrait = new MemoryStream();
        portrait.Write(original.AsSpan(0, 2));
        // APP1 Exif, TIFF little endian, orientation RightTop (6).
        portrait.Write([0xff, 0xe1, 0, 34, 0x45, 0x78, 0x69, 0x66, 0, 0, 0x49, 0x49, 42, 0, 8, 0, 0, 0,
            1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, 6, 0, 0, 0, 0, 0, 0, 0]);
        portrait.Write(original.AsSpan(2));
        Assert.Equal(240, (await inspector.InspectAsync(portrait, Ct))?.Width);
        await using var thumbnail = await inspector.CreateThumbnailAsync(portrait, TestContext.Current.CancellationToken);
        Assert.NotNull(thumbnail);
        var frame = await inspector.InspectAsync(thumbnail, Ct);
        Assert.Equal(160, frame?.Width);
        Assert.Equal(320, frame?.Height);
    }

    [Fact]
    public async Task Image_sanitization_runs_one_at_a_time_and_recovers_from_waiter_cancellation()
    {
        using var bitmap = new SKBitmap(32, 24);
        bitmap.Erase(SKColors.Teal);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var bytes = png.ToArray();

        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var firstInput = new MemoryStream(bytes);
        using var firstOutput = new BlockingStream(entered, release);
        var first = Task.Run(() => inspector.SanitizeImageAsync(firstInput, firstOutput,
            ImageSanitization.KeepSize, Ct), Ct);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);

        using var secondInput = new MemoryStream(bytes);
        using var secondOutput = new BlockingStream(secondEntered, null);
        using var cancelSecond = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        var second = inspector.SanitizeImageAsync(secondInput, secondOutput,
            ImageSanitization.KeepSize, cancelSecond.Token);
        await Task.Delay(50, Ct);
        Assert.False(secondEntered.Task.IsCompleted);
        await cancelSecond.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => second);
        Assert.False(secondEntered.Task.IsCompleted);

        release.SetResult();
        var firstResult = await first;
        Assert.NotNull(firstResult);
        Assert.Equal(32, firstResult.Width);
        Assert.Equal(24, firstResult.Height);

        using var thirdInput = new MemoryStream(bytes);
        using var thirdOutput = new MemoryStream();
        var thirdResult = await inspector.SanitizeImageAsync(thirdInput, thirdOutput,
            ImageSanitization.KeepSize, Ct);
        Assert.NotNull(thirdResult);
        Assert.True(thirdOutput.Length > 0);
    }

    [Fact]
    public async Task Image_sanitization_rejects_oversized_dimensions_from_header_without_decoding()
    {
        using var oversized = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAQAEAAAABCAIAAAAyoyvgAAAAC0lEQVR4nGNgAAIAAAUAAen63NgAAAAASUVORK5CYII="));
        using var output = new MemoryStream();
        Assert.Null(await inspector.SanitizeImageAsync(oversized, output,
            ImageSanitization.KeepSize, Ct));
        Assert.Equal(0, output.Length);
    }

    // El archivo de trabajo guarda de a 64 KB: una imagen chica falla recién al vaciar ese búfer, y una grande, mientras Skia escribe.
    // Si la falla llega a Skia no hay prueba que falle: termina el proceso entero.
    [Theory]
    [InlineData(SKEncodedImageFormat.Jpeg, 40)]
    [InlineData(SKEncodedImageFormat.Jpeg, 700)]
    [InlineData(SKEncodedImageFormat.Png, 40)]
    [InlineData(SKEncodedImageFormat.Png, 700)]
    public async Task A_full_disk_while_saving_the_clean_image_is_a_server_error_and_not_a_damaged_image(SKEncodedImageFormat format, int side)
    {
        using var bitmap = new SKBitmap(side, side, SKImageInfo.PlatformColorType, SKAlphaType.Opaque);
        new Random(248).NextBytes(bitmap.GetPixelSpan()); // Con ruido casi no se comprime.
        using var encoded = bitmap.Encode(format, 95);
        var bytes = encoded.ToArray();

        using var input = new MemoryStream(bytes);
        using var disk = new FullDisk();
        var error = await Assert.ThrowsAsync<IOException>(() => inspector.SanitizeImageAsync(input, disk,
            ImageSanitization.KeepSize, Ct));
        Assert.Equal(FullDisk.Message, error.Message);
        Assert.Equal(side == 700, disk.Length > PrivateFileBuffer.BufferSize);

        // El turno queda libre: la siguiente se limpia.
        using var next = new MemoryStream();
        Assert.NotNull(await inspector.SanitizeImageAsync(input, next,
            ImageSanitization.KeepSize, Ct));
        Assert.True(next.Length > 0);
    }

    private sealed class FullDisk : MemoryStream
    {
        internal const string Message = "No space left on device";

        public override void Write(byte[] buffer, int offset, int count)
        {
            base.Write(buffer, offset, count);
            if (Length > PrivateFileBuffer.BufferSize) throw new IOException(Message);
        }

        public override void Flush() => throw new IOException(Message);
    }

    private sealed class BlockingStream(TaskCompletionSource entered, TaskCompletionSource? release) : MemoryStream
    {
        private int enteredOnce;

        public override void Write(byte[] buffer, int offset, int count)
        {
            if (Interlocked.Exchange(ref enteredOnce, 1) == 0)
            {
                entered.TrySetResult();
                release?.Task.GetAwaiter().GetResult();
            }
            base.Write(buffer, offset, count);
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            if (Interlocked.Exchange(ref enteredOnce, 1) == 0)
            {
                entered.TrySetResult();
                release?.Task.GetAwaiter().GetResult();
            }
            base.Write(buffer);
        }
    }

    private sealed class StalledPdfInput(bool provideHeader = false) : MemoryStream("%PDF-1.7\n"u8.ToArray())
    {
        private bool _headerRead;
        public bool Started { get; private set; }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (provideHeader && !_headerRead)
            {
                _headerRead = true;
                return await base.ReadAsync(buffer, cancellationToken);
            }
            Started = true;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }

    private static MemoryStream Pdf(string? password, string? ownerPassword = null)
    {
        using var document = new PdfDocument();
        document.AddPage();
        if (password is not null) document.SecuritySettings.UserPassword = password;
        if (ownerPassword is not null) document.SecuritySettings.OwnerPassword = ownerPassword;
        var output = new MemoryStream();
        document.Save(output, closeStream: false);
        return output;
    }

    private static byte[] Box(string kind, byte[] content)
    {
        var box = new byte[8 + content.Length];
        BinaryPrimitives.WriteInt32BigEndian(box, box.Length);
        Encoding.ASCII.GetBytes(kind, box.AsSpan(4, 4));
        content.CopyTo(box, 8);
        return box;
    }

    private static MemoryStream OfficeArchive(string part, string contentType, bool addPart = true, int padding = 0,
        string? mainXml = null)
    {
        var output = new MemoryStream();
        using var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        using (var manifest = new StreamWriter(archive.CreateEntry("[Content_Types].xml").Open()))
            manifest.Write($"""<Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Override PartName="/{part}" ContentType="{contentType}"/>{new string(' ', padding)}</Types>""");
        if (addPart)
        {
            using var main = new StreamWriter(archive.CreateEntry(part).Open());
            main.Write(mainXml ?? ValidOfficeRoot(part));
        }
        return output;
    }

    private static string ValidOfficeRoot(string part) => part switch
    {
        "word/document.xml" => """<w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body /></w:document>""",
        "xl/workbook.xml" => """<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheets /></workbook>""",
        "ppt/presentation.xml" => """<p:presentation xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main"><p:sldIdLst /></p:presentation>""",
        _ => throw new ArgumentOutOfRangeException(nameof(part)),
    };

    private static MemoryStream CompoundArchive(params string[] parts) => CompoundArchive(false, parts);

    private static MemoryStream CompoundArchive(bool encrypted, params string[] parts)
    {
        var output = new MemoryStream();
        using var root = RootStorage.Create(output, flags: StorageModeFlags.LeaveOpen);
        foreach (var name in parts)
        {
            using var entry = root.CreateStream(name);
            switch (name)
            {
                case "WordDocument":
                    var fib = new byte[32];
                    fib[0] = 0xec;
                    fib[1] = 0xa5;
                    if (encrypted) fib[11] = 0x01;
                    entry.Write(fib);
                    break;
                case "Workbook":
                    entry.Write([0x09, 0x08, 4, 0, 0x00, 0x06, 0x05, 0]);
                    if (encrypted) entry.Write([0x2f, 0, 2, 0, 1, 0]);
                    entry.Write([0x0a, 0, 0, 0]);
                    break;
                default:
                    entry.WriteByte(1);
                    break;
            }
        }
        if (encrypted && parts.Contains("PowerPoint Document", StringComparer.Ordinal))
        {
            using var currentUser = root.CreateStream("Current User");
            var currentUserAtom = new byte[20];
            BinaryPrimitives.WriteUInt32LittleEndian(currentUserAtom.AsSpan(12), 0xf3d1c4df);
            currentUser.Write(currentUserAtom);
        }
        return output;
    }
}
