using System.Buffers.Binary;
using System.IO.Compression;
using System.Xml;
using ArquitecturaBaseMultitenant.Application.Models.Files;
using ArquitecturaBaseMultitenant.Domain.Common;
using OpenMcdf;
using PdfSharp.Pdf.IO;
using PdfSharp.Pdf.Security;

namespace ArquitecturaBaseMultitenant.Infrastructure.Files;

internal static class FileDocumentInspection
{
    private const int MaximumManifestBytes = 64 * 1024;
    private const int MaximumMainXmlBytes = 100 * 1024 * 1024;
    private const int MaximumXmlDepth = 256;
    private const int MaximumArchiveEntries = 16_384;
    private const int MaximumDirectoryBytes = MaximumArchiveEntries * 64;
    private const int ZipEndRecordSize = 22;
    private static ReadOnlySpan<byte> OleSignature => [0xd0, 0xcf, 0x11, 0xe0, 0xa1, 0xb1, 0x1a, 0xe1];
    private static ReadOnlySpan<byte> ZipSignature => [0x50, 0x4b, 0x03, 0x04];

    // El límite de tiempo y memoria lo impone el proceso aislado de PdfInspectionWorker.
    internal static PdfInspectionResult InspectPdf(Stream input)
    {
        try
        {
            var requiresPassword = false;
            using var pdf = PdfReader.Open(input, PdfDocumentOpenMode.Import, password =>
            {
                requiresPassword = true;
                password.Abort = true;
            });
            if (requiresPassword) return new(PdfInspectionKind.RequiresPassword);
            if (pdf is null || pdf.PageCount <= 0) return default;
            // PDFsharp reinicia IsEncrypted al importar. Conserva el objeto de cifrado que encontró en el tráiler.
            var encrypted = Array.Exists(pdf.Internals.GetAllObjects(), item => item is PdfStandardSecurityHandler);
            return new(encrypted ? PdfInspectionKind.RestrictionsOnly : PdfInspectionKind.Plain, pdf.PageCount);
        }
        catch (PdfReaderException)
        {
            return default;
        }
    }

    public static bool Recognizes(ReadOnlySpan<byte> header) =>
        header.StartsWith(OleSignature) || header.StartsWith(ZipSignature);

    public static FileContentInspection? Inspect(Stream input, ReadOnlySpan<byte> header) =>
        header.StartsWith(OleSignature) ? InspectCompoundDocument(input) : InspectOpenXml(input);

    private static FileContentInspection? InspectCompoundDocument(Stream input)
    {
        using var container = RootStorage.Open(input, StorageModeFlags.LeaveOpen);
        if (HasStream(container, "EncryptionInfo") || HasStream(container, "EncryptedPackage")
            || HasStream(container, "EncryptedSummary")) return null;
        if (container.TryOpenStream("WordDocument", out var word))
        {
            using (word) return IsWordWithoutPassword(word) ? new FileContentInspection(FileMediaTypes.Word) : null;
        }
        if (container.TryOpenStream("Workbook", out var book) || container.TryOpenStream("Book", out book))
        {
            using (book) return IsWorkbookWithoutPassword(book) ? new FileContentInspection(FileMediaTypes.Excel) : null;
        }
        return HasStream(container, "PowerPoint Document") && !IsEncryptedPresentation(container)
            ? new FileContentInspection(FileMediaTypes.PowerPoint) : null;
    }

    private static bool HasStream(RootStorage container, string name)
    {
        if (!container.TryOpenStream(name, out var file)) return false;
        using (file) return file.Length > 0;
    }

    private static bool IsWordWithoutPassword(Stream document)
    {
        Span<byte> fib = stackalloc byte[32];
        if (document.Length < fib.Length) return false;
        document.ReadExactly(fib);
        // MS-DOC FibBase: wIdent y fEncrypted.
        return BinaryPrimitives.ReadUInt16LittleEndian(fib) == 0xa5ec
            && (BinaryPrimitives.ReadUInt16LittleEndian(fib[10..]) & 0x0100) == 0;
    }

    private static bool IsWorkbookWithoutPassword(Stream book)
    {
        Span<byte> header = stackalloc byte[4];
        var first = true;
        for (var count = 0; count < MaximumArchiveEntries && book.Length - book.Position >= header.Length; count++)
        {
            book.ReadExactly(header);
            var record = BinaryPrimitives.ReadUInt16LittleEndian(header);
            var size = BinaryPrimitives.ReadUInt16LittleEndian(header[2..]);
            if (size > book.Length - book.Position || first && record is not (0x0809 or 0x0409 or 0x0209 or 0x0009)) return false;
            if (record == 0x002f) return false; // FilePass: el libro tiene cifrado.
            if (record == 0x000a) return true;  // EOF de los datos globales, antes de las hojas.
            first = false;
            book.Position += size;
        }
        return false;
    }

    private static bool IsEncryptedPresentation(RootStorage container)
    {
        if (!container.TryOpenStream("Current User", out var user)) return false;
        Span<byte> header = stackalloc byte[20];
        using (user)
        {
            if (user.Length < header.Length) return false;
            user.ReadExactly(header);
        }
        // MS-PPT CurrentUserAtom: PowerPoint 2002 can still use the clear token on an encrypted file.
        if (BinaryPrimitives.ReadUInt32LittleEndian(header[12..]) == 0xf3d1c4df) return true;
        if (!container.TryOpenStream("PowerPoint Document", out var slides)) return false;
        using (slides)
        {
            var position = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
            var record = header[..8];
            if (slides.Length - position < record.Length) return false;
            slides.Position = position;
            slides.ReadExactly(record);
            // UserEditAtom has an extra four-byte encryption-session reference when encrypted.
            return BinaryPrimitives.ReadUInt16LittleEndian(record[2..]) == 0x0ff5
                && BinaryPrimitives.ReadUInt32LittleEndian(record[4..]) == 0x20;
        }
    }

    private static FileContentInspection? InspectOpenXml(Stream input)
    {
        if (!HasBoundedCentralDirectory(input)) return null;
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        var manifest = archive.GetEntry("[Content_Types].xml");
        if (manifest is null || manifest.Length is <= 0 or > MaximumManifestBytes) return null;

        using var data = manifest.Open();
        using var xml = OpenSafeXml(data, MaximumManifestBytes);
        string? found = null;
        while (xml.Read())
        {
            if (xml.NodeType != XmlNodeType.Element || xml.Name != "Override") continue;
            var part = xml.GetAttribute("PartName");
            var type = xml.GetAttribute("ContentType");
            if (MainPartType(part, type) is not { } main || archive.GetEntry(part![1..]) is not { Length: > 0 } entry) continue;
            if (found == main.MediaType) continue;
            if (found is not null || !IsReadableMainPart(entry, main.Root, main.NamespaceFamily)) return null;
            found = main.MediaType;
        }
        return found is null ? null : new FileContentInspection(found);
    }

    private static bool IsReadableMainPart(ZipArchiveEntry part, string root, string namespaceFamily)
    {
        if (part.Length > MaximumMainXmlBytes) return false;
        using var data = part.Open();
        using var xml = OpenSafeXml(data, MaximumMainXmlBytes);
        if (xml.MoveToContent() != XmlNodeType.Element || xml.LocalName != root
            || (xml.NamespaceURI != $"http://schemas.openxmlformats.org/{namespaceFamily}/2006/main"
                && xml.NamespaceURI != $"http://purl.oclc.org/ooxml/{namespaceFamily}/main")) return false;

        // Consumimos todo el XML para rechazar una parte truncada incluso si su raíz es válida.
        while (xml.Read())
            if (xml.Depth > MaximumXmlDepth) return false;
        return true;
    }

    private static XmlReader OpenSafeXml(Stream data, int maximumCharacters) => XmlReader.Create(data, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = maximumCharacters,
    });

    // Antes de que ZipArchive materialice las entradas: solo se lee el registro final y su comentario acotado.
    private static bool HasBoundedCentralDirectory(Stream input)
    {
        if (input.Length < ZipEndRecordSize) return false;
        var length = (int)Math.Min(input.Length, ZipEndRecordSize + ushort.MaxValue);
        var tail = new byte[length];
        input.Position = input.Length - length;
        input.ReadExactly(tail);
        for (var offset = length - ZipEndRecordSize; offset >= 0; offset--)
        {
            var record = tail.AsSpan(offset);
            if (BinaryPrimitives.ReadUInt32LittleEndian(record) != 0x06054b50
                || BinaryPrimitives.ReadUInt16LittleEndian(record[20..]) != record.Length - ZipEndRecordSize) continue;
            return BinaryPrimitives.ReadUInt32LittleEndian(record[4..]) == 0
                && BinaryPrimitives.ReadUInt16LittleEndian(record[8..]) == BinaryPrimitives.ReadUInt16LittleEndian(record[10..])
                && BinaryPrimitives.ReadUInt32LittleEndian(record[12..]) <= MaximumDirectoryBytes
                && BinaryPrimitives.ReadUInt16LittleEndian(record[10..]) is > 0 and <= MaximumArchiveEntries;
        }
        return false;
    }

    private static (string MediaType, string Root, string NamespaceFamily)? MainPartType(string? part, string? type) => (part, type) switch
    {
        ("/word/document.xml", "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml") =>
            (FileMediaTypes.WordOpenXml, "document", "wordprocessingml"),
        ("/xl/workbook.xml", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml") =>
            (FileMediaTypes.ExcelOpenXml, "workbook", "spreadsheetml"),
        ("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml") =>
            (FileMediaTypes.PowerPointOpenXml, "presentation", "presentationml"),
        _ => null,
    };
}
