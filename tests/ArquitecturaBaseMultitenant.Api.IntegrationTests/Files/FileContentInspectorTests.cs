using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using ArquitecturaBaseMultitenant.Domain.Common;
using ArquitecturaBaseMultitenant.Infrastructure.Files;
using OpenMcdf;
using PdfSharp.Pdf;
using SkiaSharp;

namespace ArquitecturaBaseMultitenant.Api.IntegrationTests.Files;

public sealed class FileContentInspectorTests
{
    private readonly FileContentInspector inspector = new();

    [Theory]
    [InlineData("word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", FileMediaTypes.WordOpenXml)]
    [InlineData("xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml", FileMediaTypes.ExcelOpenXml)]
    [InlineData("ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", FileMediaTypes.PowerPointOpenXml)]
    public void Open_xml_requires_the_declared_main_part(string part, string contentType, string mediaType)
    {
        using var valid = OfficeArchive(part, contentType);
        using var noPart = OfficeArchive(part, contentType, addPart: false);
        using var malformed = OfficeArchive(part, contentType, mainXml: ValidOfficeRoot(part) + "<unfinished");
        using var wrongType = OfficeArchive(part, contentType, mainXml: "<document />");
        Assert.Equal(mediaType, inspector.Inspect(valid)?.MediaType);
        Assert.Null(inspector.Inspect(noPart));
        Assert.Null(inspector.Inspect(malformed));
        Assert.Null(inspector.Inspect(wrongType));
    }

    [Fact]
    public void Office_manifest_is_bounded()
    {
        using var large = OfficeArchive("word/document.xml",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml", padding: 65_537);
        Assert.Null(inspector.Inspect(large));
    }

    [Theory]
    [InlineData("WordDocument", FileMediaTypes.Word)]
    [InlineData("Workbook", FileMediaTypes.Excel)]
    [InlineData("PowerPoint Document", FileMediaTypes.PowerPoint)]
    public void Compound_documents_are_identified_by_their_streams(string part, string mediaType)
    {
        using var valid = CompoundArchive(part);
        Assert.Equal(mediaType, inspector.Inspect(valid)?.MediaType);
        Assert.True(valid.CanRead);
    }

    [Fact]
    public void Damaged_and_encrypted_compound_documents_are_rejected()
    {
        using var encrypted = CompoundArchive("EncryptionInfo", "EncryptedPackage", "WordDocument");
        using var damaged = new MemoryStream([0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1, 0, 0]);
        Assert.Null(inspector.Inspect(encrypted));
        Assert.Null(inspector.Inspect(damaged));
    }

    [Theory]
    [InlineData("WordDocument")]
    [InlineData("Workbook")]
    [InlineData("PowerPoint Document")]
    public void Passwords_on_older_office_formats_are_rejected(string part)
    {
        using var document = CompoundArchive(true, part);
        Assert.Null(inspector.Inspect(document));
    }

    [Fact]
    public void Text_must_be_utf8_without_nul()
    {
        using var valid = new MemoryStream(Encoding.UTF8.GetBytes("Año próximo"));
        using var binary = new MemoryStream([0x41, 0x00, 0x42]);
        using var invalidUtf8 = new MemoryStream([0xff, 0xfe]);
        Assert.Equal(FileMediaTypes.PlainText, inspector.Inspect(valid)?.MediaType);
        Assert.Null(inspector.Inspect(binary));
        Assert.Null(inspector.Inspect(invalidUtf8));
    }

    [Fact]
    public void Pdf_requires_a_readable_document_without_encryption()
    {
        using var plain = Pdf(password: null);
        using var encrypted = Pdf("privado");
        using var truncated = new MemoryStream("%PDF-1.7\n"u8.ToArray());
        Assert.Equal(FileMediaTypes.Pdf, inspector.Inspect(plain)?.MediaType);
        Assert.Null(inspector.Inspect(encrypted));
        Assert.Null(inspector.Inspect(truncated));
        Assert.True(plain.CanRead);
    }

    [Theory]
    [InlineData("isom", "soun", FileMediaTypes.AudioMp4)]
    [InlineData("mp42", "vide", FileMediaTypes.VideoMp4)]
    [InlineData("3gp5", "vide", FileMediaTypes.Video3Gpp)]
    [InlineData("qt  ", "vide", null)]
    public void Iso_media_type_comes_from_the_container_and_track(string brand, string track, string? expected)
    {
        var header = new byte[8];
        Encoding.ASCII.GetBytes(brand, header);
        var handler = new byte[12];
        Encoding.ASCII.GetBytes(track, handler.AsSpan(8));
        var tracks = Box("moov", Box("trak", Box("mdia", Box("hdlr", handler))));
        using var input = new MemoryStream([.. Box("ftyp", header), .. tracks]);
        Assert.Equal(expected, inspector.Inspect(input)?.MediaType);
    }

    [Fact]
    public async Task Image_limits_are_checked_before_decoding_and_a_small_thumbnail_is_jpeg()
    {
        using var oversized = new MemoryStream(Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAQAEAAAABCAIAAAAyoyvgAAAAC0lEQVR4nGNgAAIAAAUAAen63NgAAAAASUVORK5CYII="));
        Assert.Null(inspector.Inspect(oversized));
        Assert.Null(await inspector.CreateThumbnailAsync(oversized, TestContext.Current.CancellationToken));

        using var bitmap = new SKBitmap(480, 240);
        bitmap.Erase(SKColors.Blue);
        using var png = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        using var image = png.AsStream();
        Assert.Equal(480, inspector.Inspect(image)?.Width);
        await using var thumbnail = await inspector.CreateThumbnailAsync(image, TestContext.Current.CancellationToken);
        Assert.NotNull(thumbnail);
        var thumbnailInfo = Assert.IsType<ArquitecturaBaseMultitenant.Application.Models.Files.FileContentInspection>(
            inspector.Inspect(thumbnail));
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
        Assert.Equal(240, inspector.Inspect(portrait)?.Width);
        await using var thumbnail = await inspector.CreateThumbnailAsync(portrait, TestContext.Current.CancellationToken);
        Assert.NotNull(thumbnail);
        var frame = inspector.Inspect(thumbnail);
        Assert.Equal(160, frame?.Width);
        Assert.Equal(320, frame?.Height);
    }

    private static MemoryStream Pdf(string? password)
    {
        using var document = new PdfDocument();
        document.AddPage();
        if (password is not null) document.SecuritySettings.UserPassword = password;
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
