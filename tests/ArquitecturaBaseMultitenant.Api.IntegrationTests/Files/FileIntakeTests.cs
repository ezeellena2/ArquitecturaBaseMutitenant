using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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
    private const string UnsanitizedImagesUse = "test:raw-images";
    private const string SanitizedUse = "test:sanitized-images";
    private const string ResizedWebpUse = "test:resized-webp";
    private const string IconUse = "test:resized-icon";
    private const string VariantUse = "test:image-variants";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task Data_export_rejects_uploaded_bytes_even_if_the_caller_chooses_the_export_use()
    {
        var intake = Intake(Store(), null);
        foreach (var type in new string?[] { "application/json", "text/plain", null })
        {
            using var source = new NonSeekableFile("{}"u8.ToArray());
            var result = await intake.IntakeAsync("identity:data-export", source, new DeclaredFile("mis-datos.json", type), 12, Ct);
            Assert.Equal(FileIntakeRejection.UnsupportedType, result.Rejection);
            Assert.Equal(0, source.TotalRead);
        }
        using var json = new MemoryStream("{}"u8.ToArray());
        var ordinary = await intake.IntakeAsync(Use, json, new DeclaredFile("archivo.json", "application/json"), 12, Ct);
        Assert.Null(ordinary.File);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public async Task Data_export_streams_the_server_document_to_the_global_journal_and_can_confirm_or_discard_it()
    {
        var store = Store();
        var intake = Intake(store, null);
        static async Task WriteAsync(Utf8JsonWriter writer, CancellationToken ct)
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            await writer.FlushAsync(ct);
            writer.WriteString("value", "Texto con \"comillas\"");
            writer.WriteEndObject();
        }

        var file = await intake.StoreDataExportAsync(WriteAsync, Ct);
        Assert.Null(file.OrganizationId);
        Assert.Null(file.ThumbnailKey);
        Assert.Equal("identity:data-export", file.Use);
        Assert.Equal("mis-datos.json", file.FileName);
        Assert.Equal("application/json", file.MediaType);
        var cutoff = DateTime.UnixEpoch.AddYears(100);
        Assert.Equal([new UnconfirmedFile(file.StorageKey, null)], await store.ListUnconfirmedFilesAsync(cutoff, Ct));
        await intake.ConfirmAsync(file, Ct);
        var bytes = await ReadStoredBytesAsync(store, file.StorageKey);
        Assert.Equal(bytes.Length, file.ByteLength);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), file.Sha256);
        using var document = JsonDocument.Parse(bytes);
        Assert.Equal(1, document.RootElement.GetProperty("schemaVersion").GetInt32());
        Assert.Equal("Texto con \"comillas\"", document.RootElement.GetProperty("value").GetString());

        var abandoned = await intake.StoreDataExportAsync(WriteAsync, Ct);
        await intake.DiscardAsync(abandoned, Ct);
        Assert.Null(await store.OpenReadAsync(abandoned.StorageKey, Ct));
        Assert.Empty(await store.ListUnconfirmedFilesAsync(cutoff, Ct));
    }

    [Fact]
    public async Task Data_export_requires_global_scope_and_never_saves_an_incomplete_document()
    {
        var store = Store();
        var organization = Intake(store, Guid.NewGuid());
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            organization.StoreDataExportAsync((_, _) => throw new NotSupportedException(), Ct));

        var intake = Intake(store, null);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        await cancelled.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            intake.StoreDataExportAsync((_, _) => throw new NotSupportedException(), cancelled.Token));
        await Assert.ThrowsAsync<InvalidDataException>(() => intake.StoreDataExportAsync((writer, _) =>
        {
            writer.WriteStartObject();
            return Task.CompletedTask;
        }, Ct));
        await Assert.ThrowsAsync<InvalidDataException>(() => intake.StoreDataExportAsync((_, _) => Task.CompletedTask, Ct));
        await Assert.ThrowsAsync<IOException>(() => intake.StoreDataExportAsync(async (writer, ct) =>
        {
            writer.WriteStartObject();
            await writer.FlushAsync(ct);
            throw new IOException("Source interrupted");
        }, Ct));
        Assert.False(Directory.Exists(root));
    }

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

    [Fact]
    public async Task Sanitizing_a_rotated_jpeg_straightens_it_strips_camera_metadata_and_recalculates_metadata()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var original = RotatedQuadrantJpegWithExifAndGps(480, 240);
        var originalHash = SHA256.HashData(original);
        var declared = new DeclaredFile("captura.jpg", FileMediaTypes.Jpeg, original.Length, Convert.ToBase64String(originalHash));

        using var input = new MemoryStream(original);
        var result = await intake.IntakeAsync(SanitizedUse, input, declared, 10 * 1024 * 1024, Ct);

        var file = Assert.IsType<VerifiedFile>(result.File);
        Assert.Equal(FileMediaTypes.Jpeg, file.MediaType);
        Assert.Equal(240, file.Width);
        Assert.Equal(480, file.Height);
        Assert.NotNull(file.ThumbnailKey);

        var stored = await ReadStoredBytesAsync(store, file.StorageKey);
        Assert.Equal(stored.Length, file.ByteLength);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(stored)), file.Sha256);
        Assert.NotEqual(Convert.ToHexStringLower(originalHash), file.Sha256);

        AssertCleanJpeg(stored);
        AssertDoesNotContainAscii(stored, "Exif", "Canon", "EOS R5", "2026:12:26", "GPS-PRIVADO", "TRAILING-PAYLOAD");

        using var decodedStream = new MemoryStream(stored, writable: false);
        using var codec = SKCodec.Create(decodedStream);
        Assert.NotNull(codec);
        Assert.Equal(SKEncodedOrigin.TopLeft, codec.EncodedOrigin);
        Assert.Equal(240, codec.Info.Width);
        Assert.Equal(480, codec.Info.Height);
        Assert.True(codec.Info.ColorSpace is null || codec.Info.ColorSpace.IsSrgb);

        using var bitmap = SKBitmap.Decode(stored);
        Assert.NotNull(bitmap);
        // Al rotar 90 grados horario (RightTop): abajo-izquierda (azul) pasa arriba-izquierda y arriba-izquierda (rojo) pasa arriba-derecha.
        var topLeft = bitmap.GetPixel(60, 120);
        var topRight = bitmap.GetPixel(180, 120);
        var bottomLeft = bitmap.GetPixel(60, 360);
        var bottomRight = bitmap.GetPixel(180, 360);
        Assert.True(topLeft.Blue > 200 && topLeft.Red < 50 && topLeft.Green < 50, $"TopLeft={topLeft}");
        Assert.True(topRight.Red > 200 && topRight.Green < 50 && topRight.Blue < 50, $"TopRight={topRight}");
        Assert.True(bottomLeft.Red > 200 && bottomLeft.Green > 200 && bottomLeft.Blue < 50, $"BottomLeft={bottomLeft}");
        Assert.True(bottomRight.Green > 200 && bottomRight.Red < 50 && bottomRight.Blue < 50, $"BottomRight={bottomRight}");

        var thumb = await ReadStoredBytesAsync(store, file.ThumbnailKey);
        using var thumbStream = new MemoryStream(thumb, writable: false);
        var thumbInfo = await PdfInspectionTestFactory.CreateInspector().InspectAsync(thumbStream, Ct);
        Assert.Equal(FileMediaTypes.Jpeg, thumbInfo?.MediaType);
        Assert.Equal(160, thumbInfo?.Width);
        Assert.Equal(320, thumbInfo?.Height);
    }

    // Las esquinas del resultado, de izquierda a derecha y de arriba abajo. La imagen guardada es rojo, verde, azul y amarillo.
    // Con un valor que no existe entra como vino.
    [Theory]
    [InlineData(1, "RGBY")]
    [InlineData(2, "GRYB")]
    [InlineData(3, "YBGR")]
    [InlineData(4, "BYRG")]
    [InlineData(5, "RBGY")]
    [InlineData(6, "BRYG")]
    [InlineData(7, "YGBR")]
    [InlineData(8, "GYRB")]
    [InlineData(9, "RGBY")]
    public async Task Sanitizing_straightens_every_orientation_of_a_jpeg_and_a_png(int orientation, string corners)
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var size = orientation is >= 5 and <= 8 ? (240, 480) : (480, 240);
        (string Type, byte[] Bytes)[] images =
        [
            (FileMediaTypes.Jpeg, RotatedQuadrantJpegWithExifAndGps(480, 240, (ushort)orientation)),
            (FileMediaTypes.Png, PngTestFactory.WithExif(QuadrantImage(480, 240, SKEncodedImageFormat.Png),
                BuildExifTiffWithOrientationAndGps((ushort)orientation))),
        ];

        foreach (var (type, bytes) in images)
        {
            using var input = new MemoryStream(bytes);
            var result = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("foto", type), 1024 * 1024, Ct);
            var file = Assert.IsType<VerifiedFile>(result.File);
            Assert.Equal((type, size), (file.MediaType, (file.Width!.Value, file.Height!.Value)));
            Assert.Equal((type, corners), (type, Corners(await ReadStoredBytesAsync(store, file.StorageKey))));
        }
    }

    [Fact]
    public async Task A_use_without_image_sanitization_keeps_the_original_bytes_unchanged()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var original = RotatedQuadrantJpegWithExifAndGps(480, 240);
        var originalHash = Convert.ToHexStringLower(SHA256.HashData(original));

        using var input = new MemoryStream(original);
        var result = await intake.IntakeAsync(UnsanitizedImagesUse, input, new DeclaredFile("foto.jpg", FileMediaTypes.Jpeg), 10 * 1024 * 1024, Ct);

        var file = Assert.IsType<VerifiedFile>(result.File);
        var stored = await ReadStoredBytesAsync(store, file.StorageKey);
        Assert.Equal(original, stored);
        Assert.Equal(original.Length, file.ByteLength);
        Assert.Equal(originalHash, file.Sha256);
        Assert.Equal(240, file.Width);
        Assert.Equal(480, file.Height);
    }

    [Fact]
    public async Task Sanitizing_a_png_preserves_transparency_and_removes_chunks_and_trailing_bytes()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var upright = TransparentPngWithMetadata(40, 20);

        using var uprightInput = new MemoryStream(upright);
        var uprightResult = await intake.IntakeAsync(SanitizedUse, uprightInput, new DeclaredFile("alpha.png", FileMediaTypes.Png), 1024 * 1024, Ct);
        var uprightFile = Assert.IsType<VerifiedFile>(uprightResult.File);
        Assert.Equal(FileMediaTypes.Png, uprightFile.MediaType);
        Assert.Equal(40, uprightFile.Width);
        Assert.Equal(20, uprightFile.Height);

        var uprightStored = await ReadStoredBytesAsync(store, uprightFile.StorageKey);
        Assert.Equal(uprightStored.Length, uprightFile.ByteLength);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(uprightStored)), uprightFile.Sha256);
        AssertCleanPng(uprightStored);
        AssertDoesNotContainAscii(uprightStored, "Canon", "GPS-SECRET", "TRAILING-PNG");
        using (var bitmap = DecodeUnpremul(uprightStored))
        {
            Assert.Equal(255, bitmap.GetPixel(6, 10).Alpha);
            Assert.Equal(128, bitmap.GetPixel(22, 10).Alpha);
            Assert.Equal(0, bitmap.GetPixel(34, 10).Alpha);
        }

        // También cuando pasa por canvas (achicado): conserva opaco, semitransparente y transparente y elimina eXIf/tEXt/cola.
        var wideTransparent = TransparentPngWithMetadata(1200, 600);
        using var resizedInput = new MemoryStream(wideTransparent);
        var resizedResult = await intake.IntakeAsync(ResizedWebpUse, resizedInput, new DeclaredFile("alpha-grande.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
        var resizedFile = Assert.IsType<VerifiedFile>(resizedResult.File);
        Assert.Equal(800, resizedFile.Width);
        Assert.Equal(400, resizedFile.Height);

        var resizedStored = await ReadStoredBytesAsync(store, resizedFile.StorageKey);
        AssertCleanPng(resizedStored);
        AssertDoesNotContainAscii(resizedStored, "Canon", "GPS-SECRET", "TRAILING-PNG");
        using (var bitmap = DecodeUnpremul(resizedStored))
        {
            Assert.Equal(255, bitmap.GetPixel(100, 200).Alpha);
            Assert.InRange(bitmap.GetPixel(440, 200).Alpha, (byte)125, (byte)131);
            Assert.Equal(0, bitmap.GetPixel(700, 200).Alpha);
        }
    }

    [Fact]
    public async Task Shrinking_a_logo_with_a_color_marked_as_transparent_leaves_no_light_edge()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());

        using var input = new MemoryStream(ColorKeyedLogoPng(1_000));
        var result = await intake.IntakeAsync(ResizedWebpUse, input, new DeclaredFile("logo.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
        var file = Assert.IsType<VerifiedFile>(result.File);
        Assert.Equal((400, 400), (file.Width, file.Height));

        using var bitmap = DecodeUnpremul(await ReadStoredBytesAsync(store, file.StorageKey));
        Assert.Equal(0, bitmap.GetPixel(2, 2).Alpha);
        Assert.Equal(255, bitmap.GetPixel(200, 200).Alpha);
        var edge = Enumerable.Range(0, 400 * 400).Select(index => bitmap.GetPixel(index % 400, index / 400))
            .Where(color => color.Alpha is >= 32 and < 255).ToList();
        Assert.True(edge.Count > 100, $"El borde suavizado tiene {edge.Count} píxeles.");
        // El borde tiene que ser del color del logo, sin nada del blanco que lo rodeaba.
        var logo = bitmap.GetPixel(200, 200);
        var light = edge.Where(color => Math.Abs(color.Red - logo.Red) > 15 || Math.Abs(color.Green - logo.Green) > 15
            || Math.Abs(color.Blue - logo.Blue) > 15).ToList();
        Assert.True(light.Count == 0, $"{light.Count} de {edge.Count} píxeles del borde no son del color del logo, {logo}, como {light.FirstOrDefault()}.");
    }

    [Fact]
    public async Task Sanitizing_a_png_drops_what_was_erased_but_is_still_hidden_under_the_transparency()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var visible = new SKColor(220, 40, 30, 255);
        var erased = new SKColor(12, 34, 56, 0);
        using var drawing = new SKBitmap(new SKImageInfo(40, 20, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (var y = 0; y < drawing.Height; y++)
            for (var x = 0; x < drawing.Width; x++) drawing.SetPixel(x, y, x < 20 ? visible : erased);
        using var encoded = drawing.Encode(SKEncodedImageFormat.Png, 100);
        var original = encoded.ToArray();
        using (var before = DecodeUnpremul(original)) Assert.Equal(erased, before.GetPixel(30, 10));

        using var input = new MemoryStream(original);
        var result = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("borrado.png", FileMediaTypes.Png), 1024 * 1024, Ct);
        var file = Assert.IsType<VerifiedFile>(result.File);
        using var bitmap = DecodeUnpremul(await ReadStoredBytesAsync(store, file.StorageKey));
        Assert.Equal(visible, bitmap.GetPixel(10, 10));
        Assert.Equal(new SKColor(0, 0, 0, 0), bitmap.GetPixel(30, 10));
    }

    [Fact]
    public async Task Sanitizing_converts_non_srgb_colors_to_srgb_before_stripping_the_profile()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var linearPng = LinearSrgbPng(128, 64, 32);

        using (var originalCodec = SKCodec.Create(new MemoryStream(linearPng, writable: false)))
        {
            Assert.NotNull(originalCodec);
            Assert.NotNull(originalCodec.Info.ColorSpace);
            Assert.False(originalCodec.Info.ColorSpace.IsSrgb);
        }

        using var input = new MemoryStream(linearPng);
        var result = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("perfil.png", FileMediaTypes.Png), 1024 * 1024, Ct);
        var file = Assert.IsType<VerifiedFile>(result.File);
        var stored = await ReadStoredBytesAsync(store, file.StorageKey);

        AssertCleanPng(stored);
        using var cleanCodec = SKCodec.Create(new MemoryStream(stored, writable: false));
        Assert.NotNull(cleanCodec);
        Assert.True(cleanCodec.Info.ColorSpace is null || cleanCodec.Info.ColorSpace.IsSrgb);

        using var bitmap = DecodeUnpremul(stored);
        var pixel = bitmap.GetPixel(8, 8);
        // En sRGB lineal, (128, 64, 32) pasa a ~(188, 137, 99) al aplicar la curva sRGB; sin convertir quedaría en (128, 64, 32).
        Assert.InRange(pixel.Red, (byte)185, (byte)191);
        Assert.InRange(pixel.Green, (byte)134, (byte)140);
        Assert.InRange(pixel.Blue, (byte)96, (byte)102);
    }

    // Un navegador muestra los colores tal cual si el gamma que anota el PNG anda cerca de 2,2, y si no, los convierte.
    [Theory]
    [InlineData(45_455, 20)]
    [InlineData(45_000, 20)]
    [InlineData(55_556, 26)]
    public async Task A_png_that_only_declares_its_gamma_keeps_the_colors_a_browser_shows(int gamma, byte expected)
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var declared = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(declared, gamma);
        var row = new byte[1 + 16 * 3];
        row.AsSpan(1).Fill(20);
        var png = PngTestFactory.Create(16, 16, bitDepth: 8, colorType: 2, interlaced: false, pixels =>
        {
            for (var y = 0; y < 16; y++) pixels.Write(row);
        }, ("gAMA", declared));

        using var input = new MemoryStream(png);
        var result = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("oscuro.png", FileMediaTypes.Png), 1024 * 1024, Ct);
        var file = Assert.IsType<VerifiedFile>(result.File);
        using var bitmap = DecodeUnpremul(await ReadStoredBytesAsync(store, file.StorageKey));
        Assert.Equal(new SKColor(expected, expected, expected), bitmap.GetPixel(8, 8));
    }

    [Fact]
    public async Task Image_variants_clean_rotate_fit_and_measure_only_after_decoding_the_verified_image()
    {
        var store = Store();
        var intake = Intake(store, Guid.NewGuid());
        var logo = Assert.IsType<VerifiedFile>((await UploadVariantAsync(intake, "logo", TransparentPngWithMetadata(4000, 1000))).File);
        Assert.Equal((800, 200), (logo.Width, logo.Height));
        Assert.Equal("logo.png", logo.FileName);
        Assert.InRange(Assert.IsType<double>(logo.RelativeLuminance), 0.1, 0.4);
        var cleaned = await ReadStoredBytesAsync(store, logo.StorageKey);
        AssertCleanPng(cleaned);
        AssertDoesNotContainAscii(cleaned, "GPS-SECRET", "TRAILING-PNG");
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(cleaned)), logo.Sha256);

        var jpeg = RotatedQuadrantJpegWithExifAndGps(800, 1600);
        var photo = Assert.IsType<VerifiedFile>((await UploadVariantAsync(intake, "logo", jpeg)).File);
        Assert.Equal((800, 400), (photo.Width, photo.Height));
        Assert.Equal("logo.jpg", photo.FileName);
        var rotated = await ReadStoredBytesAsync(store, photo.StorageKey);
        AssertCleanJpeg(rotated);
        AssertDoesNotContainAscii(rotated, "Exif", "GPS-PRIVADO", "TRAILING-PAYLOAD");

        var webp = Assert.IsType<VerifiedFile>((await UploadVariantAsync(intake, "logo", TransparentGradientWebp(120, 60))).File);
        Assert.Equal(FileMediaTypes.Png, webp.MediaType);
        Assert.Equal((120, 60), (webp.Width, webp.Height));
        AssertCleanPng(await ReadStoredBytesAsync(store, webp.StorageKey));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(512)]
    public async Task Square_variant_writes_exact_dimensions_and_excludes_transparent_pixels_from_luminance(int side)
    {
        var store = Store();
        var intake = Intake(store, Guid.NewGuid());
        var icon = Assert.IsType<VerifiedFile>((await UploadVariantAsync(intake, "icon", TransparentSquarePng(side))).File);
        Assert.Equal((256, 256), (icon.Width, icon.Height));
        Assert.Equal("icon.png", icon.FileName);
        using var bitmap = DecodeUnpremul(await ReadStoredBytesAsync(store, icon.StorageKey));
        Assert.Equal((256, 256), (bitmap.Width, bitmap.Height));
        Assert.Equal(0, bitmap.GetPixel(240, 240).Alpha);
        // El único color visible es ForestGreen (#228B22), aunque ocupa solo la cuarta parte de la imagen.
        Assert.InRange(Assert.IsType<double>(icon.RelativeLuminance), 0.187, 0.191);
    }

    [Fact]
    public async Task Image_variants_reject_unknown_variants_wrong_shape_format_or_size_before_any_storage()
    {
        var intake = Intake(Store(), Guid.NewGuid());
        var square = SolidPng(64, 64, SKColors.White);
        Assert.Null((await UploadVariantAsync(intake, null, square)).File);
        Assert.Null((await UploadVariantAsync(intake, "otro", square)).File);
        Assert.Null((await UploadVariantAsync(intake, "icon", SolidPng(63, 63, SKColors.Black))).File);
        Assert.Null((await UploadVariantAsync(intake, "icon", SolidPng(64, 65, SKColors.Black))).File);
        Assert.Null((await UploadVariantAsync(intake, "icon", QuadrantImage(64, 64, SKEncodedImageFormat.Jpeg))).File);
        Assert.Null((await UploadVariantAsync(intake, "icon", TransparentGradientWebp(64, 64))).File);
        Assert.Null((await UploadVariantAsync(intake, "logo", SolidPng(1, 5000, SKColors.White))).File);
        Assert.Null((await UploadVariantAsync(intake, "logo", "<svg/>"u8.ToArray())).File);
        Assert.Null((await UploadVariantAsync(intake, "logo", square[..36])).File);
        var large = await UploadVariantAsync(intake, "logo", PaddedJpeg(5 * 1024 * 1024));
        Assert.Equal(FileIntakeRejection.TooLarge, large.Rejection);
        var cleanedTooLarge = await UploadVariantAsync(intake, "limited", square);
        Assert.Equal(FileIntakeRejection.TooLarge, cleanedTooLarge.Rejection);
        Assert.Equal(64, cleanedTooLarge.Limit);
        Assert.False(Directory.Exists(root));
    }

    private static async Task<FileIntakeResult> UploadVariantAsync(FileIntake intake, string? variant, byte[] bytes)
    {
        using var input = new MemoryStream(bytes);
        return await intake.IntakeAsync(VariantUse, input, new DeclaredFile("privado.png") { ImageVariant = variant },
            1024 * 1024, Ct);
    }

    [Fact]
    public async Task Sanitizing_can_optionally_downscale_within_bounds_without_upscaling()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());

        var wide = SolidPng(1600, 800, SKColors.SteelBlue);
        using (var input = new MemoryStream(wide))
        {
            var kept = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("captura.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
            Assert.Equal((1600, 800), (kept.File?.Width, kept.File?.Height));
            Assert.Null(kept.File?.RelativeLuminance);
        }

        using (var input = new MemoryStream(wide))
        {
            var logo = await intake.IntakeAsync(ResizedWebpUse, input, new DeclaredFile("logo.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
            Assert.Equal((800, 400), (logo.File?.Width, logo.File?.Height));
        }

        var rotated = RotatedQuadrantJpegWithExifAndGps(800, 1600);
        using (var input = new MemoryStream(rotated))
        {
            var logo = await intake.IntakeAsync(ResizedWebpUse, input, new DeclaredFile("logo-rot.jpg", FileMediaTypes.Jpeg), 5 * 1024 * 1024, Ct);
            Assert.Equal((800, 400), (logo.File?.Width, logo.File?.Height));
        }

        var square = SolidPng(1000, 1000, SKColors.SeaGreen);
        using (var input = new MemoryStream(square))
        {
            var logo = await intake.IntakeAsync(ResizedWebpUse, input, new DeclaredFile("cuadrado.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
            Assert.Equal((400, 400), (logo.File?.Width, logo.File?.Height));
        }

        var small = SolidPng(200, 100, SKColors.Coral);
        using (var input = new MemoryStream(small))
        {
            var logo = await intake.IntakeAsync(ResizedWebpUse, input, new DeclaredFile("chico.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
            Assert.Equal((200, 100), (logo.File?.Width, logo.File?.Height));
        }

        var icon = TransparentSquarePng(512);
        using (var input = new MemoryStream(icon))
        {
            var resizedIcon = await intake.IntakeAsync(IconUse, input, new DeclaredFile("icono.png", FileMediaTypes.Png), 5 * 1024 * 1024, Ct);
            var file = Assert.IsType<VerifiedFile>(resizedIcon.File);
            Assert.Equal((256, 256), (file.Width, file.Height));
            var stored = await ReadStoredBytesAsync(store, file.StorageKey);
            using var bitmap = DecodeUnpremul(stored);
            Assert.Equal(0, bitmap.GetPixel(240, 240).Alpha);
            Assert.Equal(255, bitmap.GetPixel(16, 16).Alpha);
        }
    }

    [Fact]
    public async Task Webp_is_saved_as_png_only_when_allowed_and_weight_limit_checks_incoming_bytes()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var webp = TransparentGradientWebp(200, 160);

        // Uso que no admite WebP lo rechaza igual que hoy.
        using (var disallowed = new MemoryStream(webp))
        {
            var rejected = await intake.IntakeAsync(SanitizedUse, disallowed, new DeclaredFile("captura.webp", FileMediaTypes.Webp), 1024 * 1024, Ct);
            Assert.Equal(FileIntakeRejection.UnsupportedType, rejected.Rejection);
            Assert.False(Directory.Exists(root));
        }

        // Uso que admite WebP lo guarda como PNG, conserva transparencia y controla el tope solo sobre lo que llega.
        using (var incoming = new MemoryStream(webp))
        {
            var accepted = await intake.IntakeAsync(ResizedWebpUse, incoming, new DeclaredFile("logo.webp", FileMediaTypes.Webp), webp.Length, Ct);
            var file = Assert.IsType<VerifiedFile>(accepted.File);
            Assert.Equal(FileMediaTypes.Png, file.MediaType);
            Assert.Equal("logo.png", file.FileName);
            Assert.Equal(200, file.Width);
            Assert.Equal(160, file.Height);

            var stored = await ReadStoredBytesAsync(store, file.StorageKey);
            Assert.True(stored.Length > webp.Length, $"Se esperaba PNG limpio ({stored.Length} B) más pesado que el WebP entrante ({webp.Length} B).");
            Assert.Equal(stored.Length, file.ByteLength);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(stored)), file.Sha256);
            AssertCleanPng(stored);
            using var bitmap = DecodeUnpremul(stored);
            Assert.Equal(255, bitmap.GetPixel(20, 80).Alpha);
            Assert.Equal(0, bitmap.GetPixel(180, 80).Alpha);
        }

        // Un entrante que supera el tope sigue rechazándose por peso.
        using (var tooLarge = new MemoryStream(webp))
        {
            var rejected = await intake.IntakeAsync(ResizedWebpUse, tooLarge, new DeclaredFile("logo.webp", FileMediaTypes.Webp), webp.Length - 1, Ct);
            Assert.Equal(FileIntakeRejection.TooLarge, rejected.Rejection);
        }
    }

    [Fact]
    public async Task A_huge_image_is_rejected_by_its_header_and_a_large_one_is_cleaned()
    {
        var store = Store();
        var intake = Intake(store, Guid.CreateVersion7());
        var bomb = PngTestFactory.Monochrome(16_384, 16_384);
        Assert.True(bomb.Length < 64 * 1024);

        using (var input = new MemoryStream(bomb))
        {
            var rejected = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("bomba.png", FileMediaTypes.Png), 10 * 1024 * 1024, Ct);
            Assert.Equal(FileIntakeRejection.Damaged, rejected.Rejection);
        }
        Assert.False(Directory.Exists(root));

        // 10 MB entrantes con datos pegados al final se aceptan, limpian en disco y reducen a la imagen limpia.
        var tenMegabytes = PaddedJpeg(10 * 1024 * 1024);
        using (var input = new MemoryStream(tenMegabytes))
        {
            var accepted = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("diez-mb.jpg", FileMediaTypes.Jpeg), 10 * 1024 * 1024, Ct);
            var file = Assert.IsType<VerifiedFile>(accepted.File);
            Assert.True(file.ByteLength < 64 * 1024);
            var stored = await ReadStoredBytesAsync(store, file.StorageKey);
            AssertCleanJpeg(stored);
            Assert.Equal(stored.Length, file.ByteLength);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(stored)), file.Sha256);
        }

        // Una de 25 MP está dentro de los 32 Mi px que se admiten.
        var largeValid = PngTestFactory.Monochrome(5_000, 5_000);
        Assert.True(largeValid.Length < 64 * 1024);
        using (var input = new MemoryStream(largeValid))
        {
            var accepted = await intake.IntakeAsync(SanitizedUse, input, new DeclaredFile("grande.png", FileMediaTypes.Png), 10 * 1024 * 1024, Ct);
            var file = Assert.IsType<VerifiedFile>(accepted.File);
            Assert.Equal((5_000, 5_000), (file.Width, file.Height));
            var stored = await ReadStoredBytesAsync(store, file.StorageKey);
            AssertCleanPng(stored);
            Assert.Equal(stored.Length, file.ByteLength);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(stored)), file.Sha256);
        }
    }

    [Fact]
    public void Image_sanitization_rejects_non_positive_bounds()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSanitization(maxWidth: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ImageSanitization(maxHeight: -10));
    }

    [Fact]
    public async Task A_file_pretending_to_be_an_image_is_rejected_like_today()
    {
        var intake = Intake(Store(), Guid.CreateVersion7());

        using (var executable = new MemoryStream([0x4d, 0x5a, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00]))
        {
            var result = await intake.IntakeAsync(SanitizedUse, executable, new DeclaredFile("captura.png", FileMediaTypes.Png), 1024, Ct);
            Assert.Equal(FileIntakeRejection.Damaged, result.Rejection);
        }

        using (var svg = new MemoryStream("<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"u8.ToArray()))
        {
            var result = await intake.IntakeAsync(SanitizedUse, svg, new DeclaredFile("logo.png", FileMediaTypes.Png), 1024, Ct);
            Assert.Equal(FileIntakeRejection.UnsupportedType, result.Rejection);
        }

        var validPng = SolidPng(20, 20, SKColors.Navy);
        var truncatedPng = validPng[..45];
        using (var truncated = new MemoryStream(truncatedPng))
        {
            var result = await intake.IntakeAsync(SanitizedUse, truncated, new DeclaredFile("rota.png", FileMediaTypes.Png), 4096, Ct);
            Assert.Equal(FileIntakeRejection.Damaged, result.Rejection);
        }

        var jpeg = RotatedQuadrantJpegWithExifAndGps(40, 20);
        using (var mismatched = new MemoryStream(jpeg))
        {
            var result = await intake.IntakeAsync(SanitizedUse, mismatched, new DeclaredFile("mentira.png", FileMediaTypes.Png), 100 * 1024, Ct);
            Assert.Equal(FileIntakeRejection.UnsupportedType, result.Rejection);
        }

        Assert.False(Directory.Exists(root));
    }

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private LocalFileStore Store() => new(Options.Create(new LocalFileStoreOptions { RootPath = root }));

    private static FileIntake Intake(LocalFileStore store, Guid? scope) =>
        new(store, store, PdfInspectionTestFactory.CreateInspector(), [new FileUse()], new Scope(scope));

    private static async Task<byte[]> ReadStoredBytesAsync(LocalFileStore store, string storageKey)
    {
        await using var stream = await store.OpenReadAsync(storageKey, Ct);
        Assert.NotNull(stream);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Ct);
        return copy.ToArray();
    }

    private static SKBitmap DecodeUnpremul(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(stream);
        Assert.NotNull(codec);
        var alpha = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Unpremul;
        var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKImageInfo.PlatformColorType, alpha);
        var bitmap = new SKBitmap(info);
        Assert.Equal(SKCodecResult.Success, codec.GetPixels(info, bitmap.GetPixels()));
        return bitmap;
    }

    private static void AssertDoesNotContainAscii(byte[] bytes, params string[] forbidden)
    {
        foreach (var text in forbidden)
        {
            var needle = Encoding.ASCII.GetBytes(text);
            Assert.True(bytes.AsSpan().IndexOf(needle) < 0, $"Los bytes limpios todavía contienen «{text}».");
        }
    }

    private static void AssertCleanJpeg(byte[] bytes)
    {
        Assert.True(bytes.Length > 4 && bytes[0] == 0xff && bytes[1] == 0xd8);
        var position = 2;
        while (position + 1 < bytes.Length && bytes[position] == 0xff)
        {
            var marker = bytes[position + 1];
            position += 2;
            if (marker == 0xda) break; // Start of Scan: desde acá son datos de imagen hasta EOI.
            Assert.False(marker is 0xe1 or 0xe2 or 0xed or 0xfe, $"El JPEG limpio no debe llevar el marcador 0xFF{marker:X2}.");
            if (marker is 0xd8 or 0xd9 or (>= 0xd0 and <= 0xd7)) continue;
            var segmentLength = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(position, 2));
            position += segmentLength;
        }
        Assert.Equal(0xff, bytes[^2]);
        Assert.Equal(0xd9, bytes[^1]);
    }

    private static void AssertCleanPng(byte[] bytes)
    {
        Assert.True(FileSignaturePolicy.Matches(FileMediaTypes.Png, bytes));
        var position = 8;
        var sawEnd = false;
        while (position + 12 <= bytes.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(position, 4));
            var chunk = Encoding.ASCII.GetString(bytes, position + 4, 4);
            Assert.Contains(chunk, new[] { "IHDR", "sBIT", "IDAT", "IEND" });
            position += 12 + length;
            if (chunk == "IEND")
            {
                sawEnd = true;
                break;
            }
        }
        Assert.True(sawEnd);
        Assert.Equal(bytes.Length, position);
    }

    // Rojo y verde arriba, azul y amarillo abajo: cada esquina dice de dónde salió.
    private static byte[] QuadrantImage(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var paint = new SKPaint();
            paint.Color = SKColors.Red;
            canvas.DrawRect(0, 0, width / 2f, height / 2f, paint);
            paint.Color = SKColors.Lime;
            canvas.DrawRect(width / 2f, 0, width / 2f, height / 2f, paint);
            paint.Color = SKColors.Blue;
            canvas.DrawRect(0, height / 2f, width / 2f, height / 2f, paint);
            paint.Color = SKColors.Yellow;
            canvas.DrawRect(width / 2f, height / 2f, width / 2f, height / 2f, paint);
        }

        using var encoded = bitmap.Encode(format, 92);
        return encoded.ToArray();
    }

    private static string Corners(byte[] image)
    {
        using var bitmap = SKBitmap.Decode(image);
        Assert.NotNull(bitmap);
        int[] columns = [bitmap.Width / 4, bitmap.Width * 3 / 4];
        int[] rows = [bitmap.Height / 4, bitmap.Height * 3 / 4];
        return string.Concat(rows.SelectMany(y => columns.Select(x => Name(bitmap.GetPixel(x, y)))));

        static char Name(SKColor color) => (color.Red > 127, color.Green > 127, color.Blue > 127) switch
        {
            (true, false, false) => 'R',
            (false, true, false) => 'G',
            (false, false, true) => 'B',
            (true, true, false) => 'Y',
            _ => '?',
        };
    }

    private static byte[] RotatedQuadrantJpegWithExifAndGps(int width, int height, ushort orientation = 6)
    {
        var original = QuadrantImage(width, height, SKEncodedImageFormat.Jpeg);
        var tiff = BuildExifTiffWithOrientationAndGps(orientation);
        var app1Payload = new byte[6 + tiff.Length];
        "Exif\0\0"u8.CopyTo(app1Payload);
        tiff.CopyTo(app1Payload, 6);

        var comment = "GPS-PRIVADO-12345"u8.ToArray();
        using var output = new MemoryStream();
        output.Write(original.AsSpan(0, 2));
        WriteJpegSegment(output, 0xe1, app1Payload);
        WriteJpegSegment(output, 0xfe, comment);
        output.Write(original.AsSpan(2));
        output.Write("TRAILING-PAYLOAD"u8);
        return output.ToArray();
    }

    private static byte[] PaddedJpeg(int totalLength)
    {
        var jpeg = RotatedQuadrantJpegWithExifAndGps(480, 240);
        var padded = new byte[totalLength];
        jpeg.CopyTo(padded, 0);
        return padded;
    }

    private static void WriteJpegSegment(Stream output, byte marker, ReadOnlySpan<byte> payload)
    {
        output.WriteByte(0xff);
        output.WriteByte(marker);
        Span<byte> length = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(length, (ushort)(payload.Length + 2));
        output.Write(length);
        output.Write(payload);
    }

    private static byte[] BuildExifTiffWithOrientationAndGps(ushort orientation)
    {
        var make = "Canon\0"u8.ToArray();
        var model = "EOS R5\0"u8.ToArray();
        var date = "2026:12:26 18:30:00\0"u8.ToArray();
        const int ifd0Offset = 8;
        const int ifd0Entries = 5;
        var afterIfd0 = ifd0Offset + 2 + ifd0Entries * 12 + 4;
        var makeOffset = afterIfd0;
        var modelOffset = makeOffset + make.Length;
        var dateOffset = modelOffset + model.Length;
        var gpsIfdOffset = (dateOffset + date.Length + 1) & ~1;
        const int gpsEntries = 4;
        var latOffset = gpsIfdOffset + 2 + gpsEntries * 12 + 4;
        var lonOffset = latOffset + 24;
        var total = lonOffset + 24;

        var tiff = new byte[total];
        tiff[0] = (byte)'I';
        tiff[1] = (byte)'I';
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), ifd0Offset);

        var cursor = ifd0Offset;
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(cursor), ifd0Entries);
        cursor += 2;
        WriteIfdEntry(tiff, ref cursor, 0x010f, 2, (uint)make.Length, (uint)makeOffset);
        WriteIfdEntry(tiff, ref cursor, 0x0110, 2, (uint)model.Length, (uint)modelOffset);
        WriteIfdEntry(tiff, ref cursor, 0x0112, 3, 1, orientation);
        WriteIfdEntry(tiff, ref cursor, 0x0132, 2, (uint)date.Length, (uint)dateOffset);
        WriteIfdEntry(tiff, ref cursor, 0x8825, 4, 1, (uint)gpsIfdOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(cursor), 0);

        make.CopyTo(tiff, makeOffset);
        model.CopyTo(tiff, modelOffset);
        date.CopyTo(tiff, dateOffset);

        cursor = gpsIfdOffset;
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(cursor), gpsEntries);
        cursor += 2;
        WriteIfdEntry(tiff, ref cursor, 0x0001, 2, 2, (byte)'S');
        WriteIfdEntry(tiff, ref cursor, 0x0002, 5, 3, (uint)latOffset);
        WriteIfdEntry(tiff, ref cursor, 0x0003, 2, 2, (byte)'W');
        WriteIfdEntry(tiff, ref cursor, 0x0004, 5, 3, (uint)lonOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(cursor), 0);

        WriteDmsRationals(tiff, latOffset, 34, 36, 13);
        WriteDmsRationals(tiff, lonOffset, 58, 22, 54);
        return tiff;
    }

    private static void WriteIfdEntry(byte[] buffer, ref int cursor, ushort tag, ushort type, uint count, uint value)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(cursor), tag);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(cursor + 2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(cursor + 4), count);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(cursor + 8), value);
        cursor += 12;
    }

    private static void WriteDmsRationals(byte[] buffer, int offset, uint degrees, uint minutes, uint seconds)
    {
        uint[] values = [degrees, 1, minutes, 1, seconds, 1];
        for (var index = 0; index < values.Length; index++)
            BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(offset + index * 4), values[index]);
    }

    private static byte[] TransparentPngWithMetadata(int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        var opaqueEnd = width * 2 / 5;
        var semiEnd = width * 7 / 10;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var color = x < opaqueEnd ? new SKColor(220, 40, 30, 255)
                    : x < semiEnd ? new SKColor(40, 180, 90, 128)
                    : new SKColor(0, 0, 0, 0);
                bitmap.SetPixel(x, y, color);
            }
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        var raw = data.ToArray();
        // eXIf antes de IDAT (tras firma 8 B + IHDR 25 B), tEXt antes de IEND y bytes pegados al final.
        const int afterIhdr = 8 + 25;
        using var output = new MemoryStream();
        output.Write(raw.AsSpan(0, afterIhdr));
        PngTestFactory.WriteChunk(output, "eXIf", BuildExifTiffWithOrientationAndGps(orientation: 1));
        output.Write(raw.AsSpan(afterIhdr, raw.Length - afterIhdr - 12));
        PngTestFactory.WriteChunk(output, "tEXt", "Comment\0GPS-SECRET"u8);
        output.Write(raw.AsSpan(raw.Length - 12));
        output.Write("TRAILING-PNG"u8);
        return output.ToArray();
    }

    private static byte[] LinearSrgbPng(byte r, byte g, byte b)
    {
        using var linear = SKColorSpace.CreateSrgbLinear();
        var info = new SKImageInfo(32, 32, SKColorType.Rgba8888, SKAlphaType.Opaque, linear);
        using var bitmap = new SKBitmap(info);
        var span = bitmap.GetPixelSpan();
        for (var offset = 0; offset < span.Length; offset += 4)
        {
            span[offset] = r;
            span[offset + 1] = g;
            span[offset + 2] = b;
            span[offset + 3] = 255;
        }
        using var output = new MemoryStream();
        using (var wstream = new SKManagedWStream(output, disposeManagedStream: false))
            Assert.True(bitmap.PeekPixels().Encode(wstream, SKPngEncoderOptions.Default));
        return output.ToArray();
    }

    private static byte[] SolidPng(int width, int height, SKColor color)
    {
        using var bitmap = new SKBitmap(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Opaque);
        bitmap.Erase(color);
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] TransparentSquarePng(int side)
    {
        using var bitmap = new SKBitmap(side, side, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = SKColors.ForestGreen };
            canvas.DrawRect(0, 0, side / 2f, side / 2f, paint);
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] TransparentGradientWebp(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height, SKImageInfo.PlatformColorType, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            for (var x = 0; x < width / 2; x++)
            {
                using var paint = new SKPaint { Color = new SKColor((byte)((x * 3) % 255), (byte)((x * 7) % 255), (byte)(255 - x % 255), 255) };
                canvas.DrawLine(x, 0, x, height, paint);
            }
        }
        using var data = bitmap.Encode(SKEncodedImageFormat.Webp, 80);
        return data.ToArray();
    }

    // 24 bits, con el blanco anotado como transparente y un gamma que obliga a convertir los colores.
    private static byte[] ColorKeyedLogoPng(int side)
    {
        byte[] gamma = [0, 0, 0xd9, 0x04]; // 1/1,8, el de las Mac viejas
        byte[] white = [0, 255, 0, 255, 0, 255];
        return PngTestFactory.Create(side, side, bitDepth: 8, colorType: 2, interlaced: false, pixels =>
        {
            var center = side / 2;
            var radius = side * 9L / 20;
            var row = new byte[1 + side * 3];
            for (var y = 0; y < side; y++)
            {
                for (var x = 0; x < side; x++)
                {
                    var inside = (x - center) * (long)(x - center) + (y - center) * (long)(y - center) < radius * radius;
                    ReadOnlySpan<byte> color = inside ? [180, 20, 40] : [255, 255, 255];
                    color.CopyTo(row.AsSpan(1 + x * 3));
                }
                pixels.Write(row);
            }
        }, ("gAMA", gamma), ("tRNS", white));
    }

    private sealed class FileUse : IFileUseContributor
    {
        public IReadOnlyList<FileUseDefinition> Uses { get; } =
        [
            new("identity:data-export", new Dictionary<string, long?> { ["application/json"] = null }, false),
            new(Use, new Dictionary<string, long?> { [FileMediaTypes.PlainText] = 64, [FileMediaTypes.Png] = null }, true),
            new(UnsanitizedImagesUse, new Dictionary<string, long?>
            {
                [FileMediaTypes.Jpeg] = null,
                [FileMediaTypes.Png] = null,
                [FileMediaTypes.Webp] = null,
            }, true),
            new(SanitizedUse, new Dictionary<string, long?>
            {
                [FileMediaTypes.Jpeg] = null,
                [FileMediaTypes.Png] = null,
            }, true) { ImageSanitization = ImageSanitization.KeepSize },
            new(ResizedWebpUse, new Dictionary<string, long?>
            {
                [FileMediaTypes.Jpeg] = null,
                [FileMediaTypes.Png] = null,
                [FileMediaTypes.Webp] = null,
            }, false) { ImageSanitization = new ImageSanitization(800, 400) },
            new(IconUse, new Dictionary<string, long?> { [FileMediaTypes.Png] = null }, false)
            {
                ImageSanitization = new ImageSanitization(256, 256),
            },
            new(VariantUse, new Dictionary<string, long?>
            {
                [FileMediaTypes.Png] = null,
                [FileMediaTypes.Jpeg] = null,
                [FileMediaTypes.Webp] = null,
            }, false)
            {
                ImageVariants = new Dictionary<string, ImageSanitization>(StringComparer.Ordinal)
                {
                    ["logo"] = new(800, 400) { MaxInputSide = 4000, MaxOutputBytes = 512 * 1024, MeasureLuminance = true },
                    ["icon"] = new(256, 256) { MaxInputSide = 4000, MinSquareSide = 64, RequirePng = true, MeasureLuminance = true },
                    ["limited"] = new(800, 400) { MaxOutputBytes = 64 },
                },
            },
        ];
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
